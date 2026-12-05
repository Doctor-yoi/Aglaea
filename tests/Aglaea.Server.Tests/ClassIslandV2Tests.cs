using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Aglaea.Kernel.Organization;
using Aglaea.PluginSdk.Clients;
using Aglaea.Server.Tests.Infrastructure;
using Aglaea.Testing;
using ClassIsland.Shared.Protobuf.AuditEvent;
using Google.Protobuf;
using ClassIsland.Shared.Protobuf.Client;
using ClassIsland.Shared.Protobuf.Command;
using ClassIsland.Shared.Protobuf.Enum;
using ClassIsland.Shared.Protobuf.Server;
using ClassIsland.Shared.Protobuf.Service;
using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.Extensions.DependencyInjection;
using Org.BouncyCastle.Bcpg.OpenPgp;
using PgpCore;
using static Aglaea.Server.Tests.Infrastructure.AuthApi;

namespace Aglaea.Server.Tests;

/// <summary>
/// 以未修改的 ClassIsland 2.x 客户端的方式访问 v2 兼容绑定。
/// </summary>
public sealed class ClassIslandV2Tests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly AglaeaServerFactory _factory = new(postgres, AglaeaServerFactory.ServerBuiltinPluginsPath);
    private HttpClient _root = null!;
    private GrpcChannel _channel = null!;
    private OrgNode _class1 = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        using var client = _factory.CreateClient();
        _root = _factory.CreateClient((await SetupAsync(client)).AccessToken);
        _channel = GrpcChannel.ForAddress(_factory.Server.BaseAddress,
            new GrpcChannelOptions { HttpHandler = _factory.Server.CreateHandler() });
        _class1 = await _factory.WithScopeAsync(services =>
            services.GetRequiredService<OrgService>()
                .CreateAsync(OrgNode.RootId, "1班", OrgNodeKinds.Class, cancellationToken: Ct));
    }

    public async ValueTask DisposeAsync()
    {
        _channel.Dispose();
        _root.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task BuiltinPluginsAreLoaded()
    {
        var response = await _root.GetAsync("/api/v1/plugins", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var list = await response.Content.ReadFromJsonAsync<JsonObject>(Json, Ct);
        var items = list!["items"]!.AsArray().Select(i => i!.AsObject()).ToList();
        foreach (var id in new[]
                 {
                     "aglaea.classisland.core", "aglaea.classisland.v2", "aglaea.classisland.policies",
                     "aglaea.classisland.notifications", "aglaea.classisland.profiles", "aglaea.classisland.settings",
                     "aglaea.classisland.audit", "aglaea.classisland.diagnostics", "aglaea.classisland.v3",
                 })
        {
            var plugin = items.SingleOrDefault(i => i["id"]!.GetValue<string>() == id);
            Assert.True(plugin != null, list.ToJsonString());
            Assert.True(plugin["isBuiltin"]!.GetValue<bool>());
            Assert.Equal("Loaded", plugin["status"]!.GetValue<string>());
        }
    }

    [Fact]
    public async Task RegisterWithoutCode_WaitsForApproval()
    {
        var client = new V2Client(_channel, Guid.NewGuid(), "");

        var rsp = await client.RegisterAsync();

        Assert.Equal(Retcode.Registered, rsp.Retcode);
        Assert.Contains("BEGIN PGP PUBLIC KEY BLOCK", rsp.ServerPublicKey);
        var snapshot = await GetClientAsync(client.Cuid);
        Assert.Equal(ClientApprovalState.Pending, snapshot!.ApprovalState);
        Assert.Equal(OrgNode.RootId, snapshot.OrgNodeId);
        Assert.Equal("classisland-v2", snapshot.BindingId);
        Assert.Contains("notify", snapshot.Capabilities);

        // 等待审批时只能看到组织名称，拿不到数据，也不能握手。
        var manifest = await GetManifestAsync(client.Cuid);
        Assert.Equal("Aglaea 集控", manifest["OrganizationName"]!.GetValue<string>());
        Assert.Equal("2.0.0.0", manifest["CoreVersion"]!.GetValue<string>());
        Assert.Null(manifest["ClassPlanSource"]!["Value"]);
        Assert.Equal(HttpStatusCode.NotFound,
            (await _factory.CreateClient().GetAsync($"/api/v1/client/{client.Cuid}/policy", Ct)).StatusCode);
        var begin = await client.BeginHandshakeAsync(rsp.ServerPublicKey);
        Assert.Equal(Retcode.HandshakeClientRejected, begin.Response.Retcode);

        // 再次注册：已存在。
        Assert.Equal(Retcode.Success, (await client.RegisterAsync()).Retcode);
    }

    [Fact]
    public async Task RegisterWithEnrollmentCode_JoinsNode()
    {
        var code = await CreateEnrollmentCodeAsync(_class1.Id);
        var client = new V2Client(_channel, Guid.NewGuid(), code);

        Assert.Equal(Retcode.Registered, (await client.RegisterAsync()).Retcode);

        var snapshot = await GetClientAsync(client.Cuid);
        Assert.Equal(ClientApprovalState.Approved, snapshot!.ApprovalState);
        Assert.Equal(_class1.Id, snapshot.OrgNodeId);
    }

    [Fact]
    public async Task RegisterWithInvalidCode_FallsBackToNoCode()
    {
        var client = new V2Client(_channel, Guid.NewGuid(), "高一 1 班");

        Assert.Equal(Retcode.Registered, (await client.RegisterAsync()).Retcode);

        Assert.Equal(ClientApprovalState.Pending, (await GetClientAsync(client.Cuid))!.ApprovalState);
    }

    [Fact]
    public async Task RejectedClient_CannotRegister()
    {
        var client = new V2Client(_channel, Guid.NewGuid(), "");
        await client.RegisterAsync();
        var snapshot = await GetClientAsync(client.Cuid);
        Assert.Equal(HttpStatusCode.OK,
            (await _root.PostAsync($"/api/v1/clients/{snapshot!.ClientId}/reject", null, Ct)).StatusCode);

        Assert.Equal(Retcode.HandshakeClientRejected, (await client.RegisterAsync()).Retcode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await _factory.CreateClient().GetAsync($"/api/v1/client/{client.Cuid}/manifest", Ct)).StatusCode);
    }

    [Fact]
    public async Task Handshake_RejectsWrongKeyAndRequiresBegin()
    {
        var client = new V2Client(_channel, Guid.NewGuid(), await CreateEnrollmentCodeAsync(_class1.Id));
        var key = (await client.RegisterAsync()).ServerPublicKey;

        var wrongKey = await client.BeginHandshakeAsync(key, keyIdOverride: 42);
        Assert.Equal(Retcode.HandshakeClientRejected, wrongKey.Response.Retcode);

        var ex = await Assert.ThrowsAsync<RpcException>(() => client.CompleteHandshakeAsync(true));
        Assert.Equal(StatusCode.FailedPrecondition, ex.StatusCode);

        // 客户端不信任服务器：不打开会话。
        var begin = await client.BeginHandshakeAsync(key);
        Assert.Equal(begin.Challenge, begin.Response.ChallengeTokenDecrypted);
        Assert.Equal("", (await client.CompleteHandshakeAsync(false)).SessionId);
        Assert.False((await GetClientAsync(client.Cuid))!.IsOnline);
    }

    [Fact]
    public async Task CommandStream_RequiresValidSession()
    {
        var client = new V2Client(_channel, Guid.NewGuid(), await CreateEnrollmentCodeAsync(_class1.Id));
        await client.RegisterAsync();
        client.SessionId = Guid.NewGuid().ToString();

        using var call = client.ListenCommand();
        var ex = await Assert.ThrowsAsync<RpcException>(() => call.ResponseStream.MoveNext(Ct));
        Assert.Equal(StatusCode.Unauthenticated, ex.StatusCode);

        var audit = new Audit.AuditClient(_channel);
        var auditEx = await Assert.ThrowsAsync<RpcException>(async () =>
            await audit.LogEventAsync(new AuditScReq(), client.Metadata(), cancellationToken: Ct));
        Assert.Equal(StatusCode.Unauthenticated, auditEx.StatusCode);
    }

    [Fact]
    public async Task FullFlow_DeliversConfigAndPushesUpdates()
    {
        var client = new V2Client(_channel, Guid.NewGuid(), await CreateEnrollmentCodeAsync(_class1.Id));
        var key = (await client.RegisterAsync()).ServerPublicKey;
        await client.ConnectAsync(key);
        Assert.NotNull(client.SessionId);

        var snapshot = await GetClientAsync(client.Cuid);
        Assert.True(snapshot!.IsOnline);

        using var call = client.ListenCommand();
        // 连接后通知一次 DataUpdated，使客户端获得离线期间的变更。
        Assert.Equal(CommandTypes.DataUpdated, (await NextAsync(call)).Type);

        await call.RequestStream.WriteAsync(new ClientCommandDeliverScReq { Type = CommandTypes.Ping }, Ct);
        Assert.Equal(CommandTypes.Pong, (await NextAsync(call)).Type);

        // 管理员把课表分配给班级：在线客户端收到 DataUpdated。
        var classPlanId = Guid.NewGuid();
        var created = await _root.PostAsJsonAsync("/api/v1/classisland/objects", new
        {
            kind = "ClassPlan",
            name = "周一",
            key = classPlanId,
            content = new JsonObject { ["Name"] = "周一", ["TimeLayoutId"] = Guid.NewGuid().ToString() },
        }, Json, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var objectId = (await created.Content.ReadFromJsonAsync<JsonObject>(Json, Ct))!["id"]!.GetValue<Guid>();
        var assigned = await _root.PostAsJsonAsync($"/api/v1/classisland/objects/{objectId}/assignments",
            new { targetType = "OrgNode", targetId = _class1.Id }, Json, Ct);
        Assert.Equal(HttpStatusCode.Created, assigned.StatusCode);
        Assert.Equal(CommandTypes.DataUpdated, (await NextAsync(call)).Type);

        // 客户端重新拉取清单和课表。
        var manifest = await GetManifestAsync(client.Cuid);
        Assert.Equal(1, manifest["ServerKind"]!.GetValue<int>()); // ManagementServerKind.ManagementServer
        var classPlanSource = manifest["ClassPlanSource"]!;
        Assert.Equal("{host}/api/v1/client/{cuid}/classplan", classPlanSource["Value"]!.GetValue<string>());
        Assert.True(classPlanSource["Version"]!.GetValue<int>() >= 1);
        var profile = await _factory.CreateClient().GetFromJsonAsync<JsonObject>(
            $"/api/v1/client/{client.Cuid}/classplan", Ct);
        var classPlans = profile!["ClassPlans"]!.AsObject();
        Assert.Equal("周一", classPlans[classPlanId.ToString()]!["Name"]!.GetValue<string>());

        // 客户端结束命令流：会话关闭，客户端离线。
        await call.RequestStream.CompleteAsync();
        await DrainAsync(call);
        Assert.False((await GetClientAsync(client.Cuid))!.IsOnline);
    }

    [Fact]
    public async Task Notifications_SendNowAndOnSchedule()
    {
        var online = new V2Client(_channel, Guid.NewGuid(), await CreateEnrollmentCodeAsync(_class1.Id));
        await online.ConnectAsync((await online.RegisterAsync()).ServerPublicKey);
        var offline = new V2Client(_channel, Guid.NewGuid(), await CreateEnrollmentCodeAsync(_class1.Id));
        await offline.RegisterAsync();
        using var call = online.ListenCommand();
        Assert.Equal(CommandTypes.DataUpdated, (await NextAsync(call)).Type);

        var notification = new
        {
            mask = "通知",
            content = "请到操场集合",
            durationSeconds = 8,
            repeatCount = 2,
            isEmergency = true,
            isSpeechEnabled = false,
            isEffectEnabled = true,
            isSoundEnabled = true,
            isTopmost = true,
        };
        var sent = await _root.PostAsJsonAsync("/api/v1/classisland/notifications/send",
            new { notification, orgNodeIds = new[] { _class1.Id } }, Json, Ct);
        Assert.Equal(HttpStatusCode.OK, sent.StatusCode);
        var deliveries = (await sent.Content.ReadFromJsonAsync<JsonObject>(Json, Ct))!["deliveries"]!.AsArray()
            .ToDictionary(d => d!["clientId"]!.GetValue<Guid>(), d => d!["status"]!.GetValue<string>());
        Assert.Equal("Sent", deliveries[(await GetClientAsync(online.Cuid))!.ClientId]);
        Assert.Equal("Offline", deliveries[(await GetClientAsync(offline.Cuid))!.ClientId]);

        var command = await NextNotificationAsync(call);
        var payload = SendNotification.Parser.ParseFrom(command.Payload);
        Assert.Equal("请到操场集合", payload.MessageContent);
        Assert.Equal(8, payload.DurationSeconds);
        Assert.Equal(2, payload.RepeatCounts);
        Assert.True(payload.IsEmergency);

        // 定时通知到时发送一次，之后不再有下次发送时间。
        var created = await _root.PostAsJsonAsync("/api/v1/classisland/notifications/schedules", new
        {
            name = "集合提醒",
            notification = notification with { content = "定时通知" },
            clientIds = new[] { (await GetClientAsync(online.Cuid))!.ClientId },
            recurrence = "Once",
            runAt = DateTimeOffset.UtcNow.AddSeconds(1),
            isEnabled = true,
        }, Json, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var scheduleId = (await created.Content.ReadFromJsonAsync<JsonObject>(Json, Ct))!["id"]!.GetValue<Guid>();

        command = await NextNotificationAsync(call);
        Assert.Equal("定时通知", SendNotification.Parser.ParseFrom(command.Payload).MessageContent);

        var schedule = await _root.GetFromJsonAsync<JsonObject>(
            $"/api/v1/classisland/notifications/schedules/{scheduleId}", Json, Ct);
        Assert.Null(schedule!["nextRunAt"]);
        Assert.NotNull(schedule["lastRunAt"]);
        var records = await _root.GetFromJsonAsync<JsonArray>(
            $"/api/v1/classisland/notifications/records?scheduleId={scheduleId}", Json, Ct);
        Assert.Equal("集合提醒", Assert.Single(records!)!["scheduleName"]!.GetValue<string>());

        var invalid = await _root.PostAsJsonAsync("/api/v1/classisland/notifications/send",
            new { notification = notification with { content = " " }, orgNodeIds = new[] { _class1.Id } }, Json, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task Audit_RecordsClientEvents()
    {
        var client = new V2Client(_channel, Guid.NewGuid(), await CreateEnrollmentCodeAsync(_class1.Id));
        await client.ConnectAsync((await client.RegisterAsync()).ServerPublicKey);
        var audit = new Audit.AuditClient(_channel);
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        foreach (var (type, payload) in new (AuditEvents, IMessage?)[]
                 {
                     (AuditEvents.AppStarted, null),
                     (AuditEvents.PluginInstalled, new PluginInstalled { PluginId = "demo.plugin", Version = "1.2.0" }),
                     (AuditEvents.AuthorizeFailed, new AuthorizeEvent { Level = 2 }),
                 })
        {
            var rsp = await audit.LogEventAsync(new AuditScReq
            {
                Event = type,
                Payload = payload?.ToByteString() ?? ByteString.Empty,
                TimestampUtc = now,
            }, client.Metadata(), cancellationToken: Ct);
            Assert.Equal(Retcode.Success, rsp.Retcode);
        }

        var page = await _root.GetFromJsonAsync<JsonObject>(
            $"/api/v1/classisland/audit?orgNodeId={_class1.Id}&limit=2", Json, Ct);
        var items = page!["items"]!.AsArray();
        Assert.Equal(2, items.Count);
        Assert.Equal("AuthorizeFailed", items[0]!["event"]!.GetValue<string>());
        Assert.Equal(2, items[0]!["details"]!["Level"]!.GetValue<int>());
        Assert.Equal("demo.plugin", items[1]!["details"]!["PluginId"]!.GetValue<string>());
        Assert.Equal(now, items[0]!["timestamp"]!.GetValue<DateTimeOffset>().ToUnixTimeSeconds());

        var next = page["nextBeforeId"]!.GetValue<long>();
        var rest = await _root.GetFromJsonAsync<JsonObject>(
            $"/api/v1/classisland/audit?orgNodeId={_class1.Id}&beforeId={next}", Json, Ct);
        var last = Assert.Single(rest!["items"]!.AsArray())!;
        Assert.Equal("AppStarted", last["event"]!.GetValue<string>());
        Assert.Null(last["details"]);
        Assert.Null(rest["nextBeforeId"]);

        var filtered = await _root.GetFromJsonAsync<JsonObject>(
            "/api/v1/classisland/audit?event=PluginInstalled", Json, Ct);
        Assert.All(filtered!["items"]!.AsArray(), i => Assert.Equal("PluginInstalled", i!["event"]!.GetValue<string>()));
        Assert.Equal(HttpStatusCode.BadRequest,
            (await _root.GetAsync("/api/v1/classisland/audit?event=Nope", Ct)).StatusCode);
    }

    [Fact]
    public async Task Diagnostics_PullsSnapshotsFromClient()
    {
        var client = new V2Client(_channel, Guid.NewGuid(), await CreateEnrollmentCodeAsync(_class1.Id));
        await client.ConnectAsync((await client.RegisterAsync()).ServerPublicKey);
        using var call = client.ListenCommand();
        Assert.Equal(CommandTypes.DataUpdated, (await NextAsync(call)).Type);
        var clientId = (await GetClientAsync(client.Cuid))!.ClientId;

        var pull = _root.PostAsJsonAsync($"/api/v1/classisland/diagnostics/clients/{clientId}/snapshots",
            new { types = new[] { "AppSettings", "PluginList" } }, Json, Ct);
        var upload = new ConfigUpload.ConfigUploadClient(_channel);
        for (var i = 0; i < 2; i++)
        {
            ClientCommandDeliverScRsp command;
            do
            {
                command = await NextAsync(call);
            } while (command.Type != CommandTypes.GetClientConfig);

            var request = GetClientConfig.Parser.ParseFrom(command.Payload);
            var payload = request.ConfigType == ConfigTypes.AppSettings ? """{"Theme":1}""" : """["demo.plugin"]""";
            var rsp = await upload.UploadConfigAsync(new ConfigUploadScReq
            {
                RequestGuidId = request.RequestGuid,
                Payload = payload,
            }, client.Metadata(), cancellationToken: Ct);
            Assert.Equal(Retcode.Success, rsp.Retcode);
        }

        var response = await pull;
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var results = (await response.Content.ReadFromJsonAsync<JsonArray>(Json, Ct))!
            .ToDictionary(r => r!["type"]!.GetValue<string>(), r => r!);
        Assert.Equal("Saved", results["AppSettings"]!["status"]!.GetValue<string>());
        Assert.Equal("Saved", results["PluginList"]!["status"]!.GetValue<string>());

        var list = await _root.GetFromJsonAsync<JsonArray>(
            $"/api/v1/classisland/diagnostics/clients/{clientId}/snapshots?type=AppSettings", Json, Ct);
        var id = Assert.Single(list!)!["id"]!.GetValue<Guid>();
        var detail = await _root.GetFromJsonAsync<JsonObject>($"/api/v1/classisland/diagnostics/snapshots/{id}", Json, Ct);
        Assert.Equal("""{"Theme":1}""", detail!["content"]!.GetValue<string>());

        // 不支持的类型直接报错。
        Assert.Equal(HttpStatusCode.BadRequest, (await _root.PostAsJsonAsync(
            $"/api/v1/classisland/diagnostics/clients/{clientId}/snapshots",
            new { types = new[] { "UnspecifiedConfig" } }, Json, Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent,
            (await _root.DeleteAsync($"/api/v1/classisland/diagnostics/snapshots/{id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await _root.GetAsync($"/api/v1/classisland/diagnostics/snapshots/{id}", Ct)).StatusCode);
    }

    [Fact]
    public async Task Reject_ClosesCommandStream()
    {
        var client = new V2Client(_channel, Guid.NewGuid(), await CreateEnrollmentCodeAsync(_class1.Id));
        await client.ConnectAsync((await client.RegisterAsync()).ServerPublicKey);
        using var call = client.ListenCommand();
        Assert.Equal(CommandTypes.DataUpdated, (await NextAsync(call)).Type);
        var snapshot = await GetClientAsync(client.Cuid);

        Assert.Equal(HttpStatusCode.OK,
            (await _root.PostAsync($"/api/v1/clients/{snapshot!.ClientId}/reject", null, Ct)).StatusCode);

        await DrainAsync(call);
        Assert.False((await GetClientAsync(client.Cuid))!.IsOnline);
    }

    [Fact]
    public async Task UnRegister_RequiresSessionAndRemovesClient()
    {
        var client = new V2Client(_channel, Guid.NewGuid(), await CreateEnrollmentCodeAsync(_class1.Id));
        var service = new ClientRegister.ClientRegisterClient(_channel);
        var request = new ClientRegisterCsReq { ClientUid = client.Cuid.ToString() };

        // 只凭 CUID 不能注销。
        await client.ConnectAsync((await client.RegisterAsync()).ServerPublicKey);
        var anonymous = await Assert.ThrowsAsync<RpcException>(async () =>
            await service.UnRegisterAsync(request, cancellationToken: Ct));
        Assert.Equal(StatusCode.Unauthenticated, anonymous.StatusCode);
        Assert.NotNull(await GetClientAsync(client.Cuid));

        var rsp = await service.UnRegisterAsync(request, client.Metadata(), cancellationToken: Ct);

        Assert.Equal(Retcode.Success, rsp.Retcode);
        Assert.Null(await GetClientAsync(client.Cuid));
    }

    private static async Task<ClientCommandDeliverScRsp> NextAsync(
        AsyncDuplexStreamingCall<ClientCommandDeliverScReq, ClientCommandDeliverScRsp> call)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        Assert.True(await call.ResponseStream.MoveNext(timeout.Token), "命令流意外结束。");
        return call.ResponseStream.Current;
    }

    /// <summary>
    /// 等待下一条通知指令，跳过期间的 DataUpdated（如同节点的其他客户端注册引起的配置刷新）。
    /// </summary>
    private static async Task<ClientCommandDeliverScRsp> NextNotificationAsync(
        AsyncDuplexStreamingCall<ClientCommandDeliverScReq, ClientCommandDeliverScRsp> call)
    {
        while (true)
        {
            var command = await NextAsync(call);
            if (command.Type != CommandTypes.DataUpdated)
            {
                Assert.Equal(CommandTypes.SendNotification, command.Type);
                return command;
            }
        }
    }

    /// <summary>
    /// 读完命令流，直到服务器结束它。
    /// </summary>
    private static async Task DrainAsync(
        AsyncDuplexStreamingCall<ClientCommandDeliverScReq, ClientCommandDeliverScRsp> call)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (await call.ResponseStream.MoveNext(timeout.Token))
        {
        }
    }

    private async Task<JsonObject> GetManifestAsync(Guid cuid)
    {
        var response = await _factory.CreateClient().GetAsync($"/api/v1/client/{cuid}/manifest", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonObject>(Ct))!;
    }

    private Task<ClientSnapshot?> GetClientAsync(Guid cuid) =>
        _factory.WithScopeAsync(services =>
            services.GetRequiredService<IClientDirectory>().GetByCuidAsync(cuid, Ct));

    private Task<string> CreateEnrollmentCodeAsync(Guid orgNodeId) =>
        _factory.WithScopeAsync(async services =>
            (await services.GetRequiredService<EnrollmentCodeService>()
                .CreateAsync(orgNodeId, false, cancellationToken: Ct)).Code);

    /// <summary>
    /// 按 ClassIsland 2.x 客户端的方式调用 v2 协议。
    /// </summary>
    private sealed class V2Client(GrpcChannel channel, Guid cuid, string classIdentity)
    {
        public Guid Cuid { get; } = cuid;

        public string? SessionId { get; set; }

        public Metadata Metadata() => new()
        {
            { "cuid", Cuid.ToString() },
            { "protocol_name", "Cyrene_MSP" },
            { "protocol_version", "2.0.0.0" },
            { "session", SessionId ?? "" },
        };

        public async Task<ClientRegisterScRsp> RegisterAsync() =>
            await new ClientRegister.ClientRegisterClient(channel).RegisterAsync(new ClientRegisterCsReq
            {
                ClientUid = Cuid.ToString(),
                ClientId = classIdentity,
                ClientMac = "00:11:22:33:44:55",
            }, Metadata(), cancellationToken: Ct);

        public async Task<(HandshakeScBeginHandShakeRsp Response, string Challenge)> BeginHandshakeAsync(
            string publicKey, long? keyIdOverride = null)
        {
            long keyId;
            using (var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(publicKey)))
            using (var decoder = PgpUtilities.GetDecoderStream(stream))
            {
                keyId = new PgpPublicKeyRing(decoder).GetPublicKey().KeyId;
            }

            var challenge = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
            using var pgp = new PGP(new EncryptionKeys(publicKey));
            var encrypted = await pgp.EncryptAsync(challenge);
            var rsp = await new Handshake.HandshakeClient(channel).BeginHandshakeAsync(
                new HandshakeScBeginHandShakeReq
                {
                    ClientUid = Cuid.ToString(),
                    ClientMac = "00:11:22:33:44:55",
                    ChallengeTokenEncrypted = encrypted,
                    RequestedServerKeyId = keyIdOverride ?? keyId,
                }, Metadata(), cancellationToken: Ct);
            return (rsp, challenge);
        }

        public async Task<HandshakeScCompleteHandshakeRsp> CompleteHandshakeAsync(bool accepted) =>
            await new Handshake.HandshakeClient(channel).CompleteHandshakeAsync(
                new HandshakeScCompleteHandshakeReq { Accepted = accepted }, Metadata(), cancellationToken: Ct);

        /// <summary>
        /// 握手并保存会话。
        /// </summary>
        public async Task ConnectAsync(string publicKey)
        {
            var begin = await BeginHandshakeAsync(publicKey);
            Assert.Equal(Retcode.Success, begin.Response.Retcode);
            Assert.Equal(begin.Challenge, begin.Response.ChallengeTokenDecrypted);
            var complete = await CompleteHandshakeAsync(true);
            Assert.Equal(Retcode.Success, complete.Retcode);
            SessionId = complete.SessionId;
        }

        public AsyncDuplexStreamingCall<ClientCommandDeliverScReq, ClientCommandDeliverScRsp> ListenCommand() =>
            new ClientCommandDeliver.ClientCommandDeliverClient(channel).ListenCommand(Metadata(),
                cancellationToken: Ct);
    }
}
