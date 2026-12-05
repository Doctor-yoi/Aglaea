using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aglaea.Kernel.Clients;
using Aglaea.Kernel.Organization;
using Aglaea.Plugins.ClassIsland.V3.Protocol;
using Aglaea.PluginSdk.Clients;
using Aglaea.Server.Tests.Infrastructure;
using Aglaea.Testing;
using ClassIsland.Shared.Protobuf.Command;
using ClassIsland.Shared.Protobuf.Enum;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.Extensions.DependencyInjection;
using static Aglaea.Server.Tests.Infrastructure.AuthApi;
using ProtoClientInfo = Aglaea.Plugins.ClassIsland.V3.Protocol.ClientInfo;

namespace Aglaea.Server.Tests;

/// <summary>
/// 以 v3 客户端的方式访问 v3 绑定。签名内容按 doc/protocol/v3.md 独立实现，以验证文档与实现一致。
/// </summary>
public sealed class ClassIslandV3Tests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly AglaeaServerFactory _factory = new(postgres, AglaeaServerFactory.ServerBuiltinPluginsPath);
    private HttpClient _root = null!;
    private GrpcChannel _channel = null!;
    private OrgNode _class1 = null!;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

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
    public async Task ServerInfo_AdvertisesV3AndServerKey()
    {
        var info = await new ManagementV3.ManagementV3Client(_channel)
            .GetServerInfoAsync(new GetServerInfoRequest(), cancellationToken: Ct);

        Assert.Contains(3, info.ProtocolVersions);
        Assert.Equal("Aglaea 集控", info.OrganizationName);
        using var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(info.ServerPublicKey.Span, out _);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(info.ServerPublicKey.Span))[..16], info.ServerKeyId);
    }

    [Fact]
    public async Task RegisterWithoutCode_WaitsForApproval()
    {
        using var client = new V3Client(_channel, _factory);

        var rsp = await client.RegisterAsync("");

        Assert.Equal(RegisterResult.Pending, rsp.Result);
        var snapshot = await GetClientAsync(client.Cuid);
        Assert.Equal(ClientApprovalState.Pending, snapshot!.ApprovalState);
        Assert.Equal("classisland-v3", snapshot.BindingId);
        Assert.Equal("测试电脑", snapshot.ComputerName);
        Assert.Contains("plugin.install", snapshot.Capabilities);

        var begin = await client.BeginSessionAsync();
        Assert.Equal(SessionResult.Pending, begin.Result);
    }

    [Fact]
    public async Task ApprovedClient_EstablishesSessionAndStream()
    {
        using var client = new V3Client(_channel, _factory);
        Assert.Equal(RegisterResult.Approved, (await client.RegisterAsync(await CreateEnrollmentCodeAsync(_class1.Id))).Result);
        var snapshot = await GetClientAsync(client.Cuid);
        Assert.Equal(_class1.Id, snapshot!.OrgNodeId);

        // 没有会话时不能拉取数据。
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v3/client/manifest")).StatusCode);

        await client.OpenSessionAsync();
        Assert.True((await GetClientAsync(client.Cuid))!.IsOnline);

        using var call = client.Connect();
        var first = await NextAsync(call);
        Assert.Equal((int)CommandTypes.DataUpdated, first.Command.Type);

        await call.RequestStream.WriteAsync(new ClientMessage { Heartbeat = new Heartbeat() }, Ct);
        Assert.Equal(ServerMessage.BodyOneofCase.Heartbeat, (await NextAsync(call)).BodyCase);

        // 能力更新。
        await call.RequestStream.WriteAsync(new ClientMessage
        {
            Capabilities = new CapabilitiesUpdate { Capabilities = { "notify", "plugin.install", "plugin:demo@1.0.0" } },
        }, Ct);
        await WaitUntilAsync(async () => (await GetClientAsync(client.Cuid))!.Capabilities.Contains("plugin:demo@1.0.0"));

        // 分配课表后客户端收到 DataUpdated，并在会话内经 v3 路径拉取清单与数据。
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
        Assert.Equal(HttpStatusCode.Created, (await _root.PostAsJsonAsync(
            $"/api/v1/classisland/objects/{objectId}/assignments",
            new { targetType = "OrgNode", targetId = _class1.Id }, Json, Ct)).StatusCode);
        Assert.Equal((int)CommandTypes.DataUpdated, (await NextAsync(call)).Command.Type);

        var manifestResponse = await client.GetAsync("/api/v3/client/manifest");
        Assert.Equal(HttpStatusCode.OK, manifestResponse.StatusCode);
        var manifest = (await manifestResponse.Content.ReadFromJsonAsync<JsonObject>(Ct))!;
        Assert.Equal("{host}/api/v3/client/classplan", manifest["ClassPlanSource"]!["Value"]!.GetValue<string>());
        var profileResponse = await client.GetAsync("/api/v3/client/classplan");
        Assert.Equal(HttpStatusCode.OK, profileResponse.StatusCode);
        var profile = (await profileResponse.Content.ReadFromJsonAsync<JsonObject>(Ct))!;
        Assert.Equal("周一", profile["ClassPlans"]![classPlanId.ToString()]!["Name"]!.GetValue<string>());

        // 通过核心插件的指令通道（经由通知接口）发送指令。
        var notification = new
        {
            mask = "通知", content = "v3 通知", durationSeconds = 5, repeatCount = 1, isEmergency = false,
            isSpeechEnabled = false, isEffectEnabled = false, isSoundEnabled = false, isTopmost = false,
        };
        var sent = await _root.PostAsJsonAsync("/api/v1/classisland/notifications/send",
            new { notification, orgNodeIds = new[] { _class1.Id } }, Json, Ct);
        Assert.Equal(HttpStatusCode.OK, sent.StatusCode);
        // 之前的变更可能再触发一次 DataUpdated，跳过。
        Command command;
        do
        {
            command = (await NextAsync(call)).Command;
        } while (command?.Type == (int)CommandTypes.DataUpdated);
        Assert.Equal((int)CommandTypes.SendNotification, command!.Type);
        Assert.Equal("v3 通知", SendNotification.Parser.ParseFrom(command.Payload).MessageContent);

        await call.RequestStream.CompleteAsync();
        await WaitUntilAsync(async () => !(await GetClientAsync(client.Cuid))!.IsOnline);
    }

    [Fact]
    public async Task Session_RejectsBadSignatureAndReusedNonce()
    {
        using var client = new V3Client(_channel, _factory);
        await client.RegisterAsync(await CreateEnrollmentCodeAsync(_class1.Id));
        var api = new ManagementV3.ManagementV3Client(_channel);

        var begin = await client.BeginSessionAsync();
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var forged = await api.CompleteSessionAsync(new CompleteSessionRequest
        {
            Cuid = client.Cuid.ToString(),
            Nonce = begin.Nonce,
            Signature = ByteString.CopyFrom(other.SignData(SessionPayload(client.Cuid, begin.Nonce.Span),
                HashAlgorithmName.SHA256)),
        }, cancellationToken: Ct);
        Assert.Equal(SessionResult.Invalid, forged.Result);

        // 随机数只能使用一次，即使签名正确。
        var reused = await api.CompleteSessionAsync(client.SignedComplete(begin.Nonce), cancellationToken: Ct);
        Assert.Equal(SessionResult.Invalid, reused.Result);

        // 没有会话不能打开消息流。
        using var call = new ManagementV3.ManagementV3Client(_channel).Connect(new Metadata
        {
            { "cuid", client.Cuid.ToString() }, { "session", Guid.NewGuid().ToString() },
        }, cancellationToken: Ct);
        var ex = await Assert.ThrowsAsync<RpcException>(() => call.ResponseStream.MoveNext(Ct));
        Assert.Equal(StatusCode.Unauthenticated, ex.StatusCode);
    }

    [Fact]
    public async Task Register_WithDifferentKey_RequiresReset()
    {
        using var client = new V3Client(_channel, _factory);
        await client.RegisterAsync(await CreateEnrollmentCodeAsync(_class1.Id));

        using var reinstalled = new V3Client(_channel, _factory, client.Cuid);
        Assert.Equal(RegisterResult.Invalid, (await reinstalled.RegisterAsync("")).Result);

        var clientId = (await GetClientAsync(client.Cuid))!.ClientId;
        Assert.Equal(HttpStatusCode.NoContent,
            (await _root.DeleteAsync($"/api/v1/classisland/v3/clients/{clientId}/key", Ct)).StatusCode);

        // 重置后用新密钥注册，保留原来的节点与审批状态。
        Assert.Equal(RegisterResult.Approved, (await reinstalled.RegisterAsync("")).Result);
        Assert.Equal(_class1.Id, (await GetClientAsync(client.Cuid))!.OrgNodeId);
        await reinstalled.OpenSessionAsync();
    }

    private static async Task<ServerMessage> NextAsync(AsyncDuplexStreamingCall<ClientMessage, ServerMessage> call)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        Assert.True(await call.ResponseStream.MoveNext(timeout.Token));
        return call.ResponseStream.Current;
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        for (var i = 0; i < 100; i++)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(100, Ct);
        }

        Assert.Fail("等待条件超时。");
    }

    private Task<ClientSnapshot?> GetClientAsync(Guid cuid) =>
        _factory.WithScopeAsync(services =>
            services.GetRequiredService<IClientDirectory>().GetByCuidAsync(cuid, Ct));

    private Task<string> CreateEnrollmentCodeAsync(Guid orgNodeId) =>
        _factory.WithScopeAsync(async services =>
            (await services.GetRequiredService<EnrollmentCodeService>()
                .CreateAsync(orgNodeId, false, cancellationToken: Ct)).Code);

    private static byte[] Payload(string prefix, ReadOnlySpan<byte> data) =>
        [.. Encoding.UTF8.GetBytes(prefix), .. data];

    internal static byte[] SessionPayload(Guid cuid, ReadOnlySpan<byte> nonce) =>
        Payload($"classisland-v3-session:{cuid:D}:", nonce);

    internal static byte[] ServerPayload(Guid cuid, ReadOnlySpan<byte> nonce) =>
        Payload($"classisland-v3-server:{cuid:D}:", nonce);

    internal static byte[] RegisterPayload(Guid cuid, ReadOnlySpan<byte> publicKey) =>
        Payload($"classisland-v3-register:{cuid:D}:", publicKey);

    internal static byte[] PluginPayload(string pluginId, string version, ReadOnlySpan<byte> sha256) =>
        Payload($"classisland-v3-plugin:{pluginId}:{version}:", sha256);

    /// <summary>
    /// 按 v3 协议工作的模拟客户端。
    /// </summary>
    internal sealed class V3Client(GrpcChannel channel, AglaeaServerFactory factory, Guid? cuid = null) : IDisposable
    {
        private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        public Guid Cuid { get; } = cuid ?? Guid.NewGuid();

        public string? SessionId { get; private set; }

        public byte[]? ServerPublicKey { get; private set; }

        private ManagementV3.ManagementV3Client Api { get; } = new(channel);

        public void Dispose() => _key.Dispose();

        public Metadata Metadata() => new() { { "cuid", Cuid.ToString() }, { "session", SessionId ?? "" } };

        public async Task<RegisterResponse> RegisterAsync(string enrollmentCode)
        {
            var publicKey = _key.ExportSubjectPublicKeyInfo();
            var rsp = await Api.RegisterAsync(new RegisterRequest
            {
                Cuid = Cuid.ToString(),
                ClientPublicKey = ByteString.CopyFrom(publicKey),
                EnrollmentCode = enrollmentCode,
                ClientInfo = new ProtoClientInfo
                {
                    ClientVersion = "2.1.0.0",
                    ComputerName = "测试电脑",
                    OsDescription = "Test OS",
                    ClientStartTime = Timestamp.FromDateTimeOffset(DateTimeOffset.UtcNow),
                    NetworkInterfaces = { new NetworkInterface { Name = "en0", MacAddress = "aa:bb:cc:dd:ee:ff", IpAddresses = { "10.0.0.2" } } },
                },
                Capabilities = { "notify", "restart", "plugin.install", "plugin.channel" },
                Signature = ByteString.CopyFrom(_key.SignData(RegisterPayload(Cuid, publicKey), HashAlgorithmName.SHA256)),
            }, cancellationToken: Ct);
            if (!rsp.ServerPublicKey.IsEmpty)
            {
                ServerPublicKey = rsp.ServerPublicKey.ToByteArray();
            }

            return rsp;
        }

        public async Task<BeginSessionResponse> BeginSessionAsync() =>
            await Api.BeginSessionAsync(new BeginSessionRequest { Cuid = Cuid.ToString() }, cancellationToken: Ct);

        public CompleteSessionRequest SignedComplete(ByteString nonce) => new()
        {
            Cuid = Cuid.ToString(),
            Nonce = nonce,
            Signature = ByteString.CopyFrom(_key.SignData(SessionPayload(Cuid, nonce.Span), HashAlgorithmName.SHA256)),
            Capabilities = { "notify", "restart", "plugin.install", "plugin.channel" },
        };

        /// <summary>
        /// 建立会话，并验证服务器签名。
        /// </summary>
        public async Task OpenSessionAsync()
        {
            var begin = await BeginSessionAsync();
            Assert.Equal(SessionResult.Ok, begin.Result);
            using var serverKey = ECDsa.Create();
            serverKey.ImportSubjectPublicKeyInfo(ServerPublicKey, out _);
            Assert.True(serverKey.VerifyData(ServerPayload(Cuid, begin.Nonce.Span), begin.ServerSignature.Span,
                HashAlgorithmName.SHA256));

            var complete = await Api.CompleteSessionAsync(SignedComplete(begin.Nonce), cancellationToken: Ct);
            Assert.Equal(SessionResult.Ok, complete.Result);
            Assert.Equal(10, complete.HeartbeatIntervalSeconds);
            SessionId = complete.SessionId;
        }

        public AsyncDuplexStreamingCall<ClientMessage, ServerMessage> Connect() =>
            Api.Connect(Metadata(), cancellationToken: Ct);

        public async Task<HttpResponseMessage> GetAsync(string path)
        {
            using var http = factory.CreateClient();
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Add("cuid", Cuid.ToString());
            request.Headers.Add("session", SessionId ?? "");
            return await http.SendAsync(request, Ct);
        }
    }
}
