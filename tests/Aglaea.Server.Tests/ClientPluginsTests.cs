using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Aglaea.Kernel.Clients;
using Aglaea.Kernel.Organization;
using Aglaea.Plugins.ClassIsland.V3.Protocol;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Plugins;
using Aglaea.Server.Tests.Infrastructure;
using Aglaea.Testing;
using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.Extensions.DependencyInjection;
using static Aglaea.Server.Tests.Infrastructure.AuthApi;
using V3Client = Aglaea.Server.Tests.ClassIslandV3Tests.V3Client;

namespace Aglaea.Server.Tests;

/// <summary>
/// 客户端插件下发：上传内嵌客户端包的服务端插件，分配后由 v3 客户端校验签名、下载并回报结果。
/// </summary>
public sealed class ClientPluginsTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string ClientPluginId = "aglaea.test.client";
    private const string ClientPluginVersion = "1.2.0.0";
    private const string SampleAssembly = "Aglaea.TestPlugins.Sample.dll";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private AglaeaServerFactory _factory = new(postgres, AglaeaServerFactory.ServerBuiltinPluginsPath);
    private string _rootToken = null!;
    private HttpClient _root = null!;
    private GrpcChannel _channel = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        using var client = _factory.CreateClient();
        _rootToken = (await SetupAsync(client)).AccessToken;
        _root = _factory.CreateClient(_rootToken);

        // 上传内嵌客户端包的服务端插件，重启后生效。
        var content = new MultipartFormDataContent();
        content.Add(new StreamContent(ServerPackage()), "package", "sample.cipx");
        Assert.Equal(HttpStatusCode.Accepted, (await _root.PostAsync("/api/v1/plugins", content, Ct)).StatusCode);
        _root.Dispose();
        _factory = await _factory.RestartAsync();
        _root = _factory.CreateClient(_rootToken);
        _channel = GrpcChannel.ForAddress(_factory.Server.BaseAddress,
            new GrpcChannelOptions { HttpHandler = _factory.Server.CreateHandler() });
    }

    public async ValueTask DisposeAsync()
    {
        _channel.Dispose();
        _root.Dispose();
        await _factory.DisposeAsync();
    }

    private static readonly byte[] ClientPackageBytes = new TestPackageBuilder()
        .WithManifest($"""
            id: {ClientPluginId}
            name: "测试客户端插件"
            description: 由测试插件内嵌
            entranceAssembly: Test.Client.dll
            apiVersion: 2.0.0.0
            version: {ClientPluginVersion}
            author: tester
            """)
        .WithEntry("Test.Client.dll", "fake")
        .Build().ToArray();

    private static MemoryStream ServerPackage() =>
        new TestPackageBuilder()
            .WithManifest($"""
                id: aglaea.test.sample
                name: 示例插件
                version: 1.0.0
                apiVersion: {SdkInfo.ApiVersion}
                author: tester
                entranceAssembly: {SampleAssembly}
                host: {PluginManifest.AglaeaHost}
                clientPackage:
                  path: client/test.cipx
                  minClientVersion: 2.0.0.0
                """)
            .WithEntry(SampleAssembly,
                File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "test-plugins", SampleAssembly)))
            .WithEntry("client/test.cipx", ClientPackageBytes)
            .Build();

    [Fact]
    public async Task ListsEmbeddedClientPackages()
    {
        var packages = (await _root.GetFromJsonAsync<JsonArray>("/api/v1/classisland/client-plugins/packages",
            Json, Ct))!;
        var package = Assert.Single(packages)!;
        Assert.Equal(ClientPluginId, package["pluginId"]!.GetValue<string>());
        Assert.Equal("测试客户端插件", package["name"]!.GetValue<string>());
        Assert.Equal(ClientPluginVersion, package["version"]!.GetValue<string>());
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(ClientPackageBytes)),
            package["sha256"]!.GetValue<string>());
        Assert.Equal("aglaea.test.sample", package["sourcePluginId"]!.GetValue<string>());

        var unknown = await _root.PostAsJsonAsync("/api/v1/classisland/client-plugins/assignments",
            new { pluginId = "missing", targetType = "OrgNode", targetId = OrgNode.RootId }, Json, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
    }

    [Fact]
    public async Task AssignedPluginIsInstalledAndUninstalled()
    {
        var class1 = await _factory.WithScopeAsync(services =>
            services.GetRequiredService<OrgService>()
                .CreateAsync(OrgNode.RootId, "1班", OrgNodeKinds.Class, cancellationToken: Ct));
        using var client = new V3Client(_channel, _factory);
        var code = await _factory.WithScopeAsync(async services =>
            (await services.GetRequiredService<EnrollmentCodeService>()
                .CreateAsync(class1.Id, false, cancellationToken: Ct)).Code);
        Assert.Equal(RegisterResult.Approved, (await client.RegisterAsync(code)).Result);
        await client.OpenSessionAsync();
        using var call = client.Connect();
        Assert.Equal(ServerMessage.BodyOneofCase.Command, (await NextAsync(call)).BodyCase);
        var clientId = (await GetClientIdAsync(client.Cuid))!.Value;

        // 分配给上级节点：客户端通过继承收到签名的安装指令。
        var assigned = await _root.PostAsJsonAsync("/api/v1/classisland/client-plugins/assignments",
            new { pluginId = ClientPluginId, targetType = "OrgNode", targetId = OrgNode.RootId }, Json, Ct);
        Assert.Equal(HttpStatusCode.Created, assigned.StatusCode);
        var assignmentId = (await assigned.Content.ReadFromJsonAsync<JsonObject>(Json, Ct))!["id"]!.GetValue<Guid>();
        Assert.Equal(HttpStatusCode.Conflict, (await _root.PostAsJsonAsync(
            "/api/v1/classisland/client-plugins/assignments",
            new { pluginId = ClientPluginId, targetType = "OrgNode", targetId = OrgNode.RootId }, Json, Ct)).StatusCode);

        var install = (await NextOfAsync(call, ServerMessage.BodyOneofCase.InstallPlugin)).InstallPlugin;
        Assert.Equal(ClientPluginId, install.PluginId);
        Assert.Equal(ClientPluginVersion, install.Version);
        Assert.Equal(SHA256.HashData(ClientPackageBytes), install.Sha256.ToByteArray());
        using (var serverKey = ECDsa.Create())
        {
            serverKey.ImportSubjectPublicKeyInfo(client.ServerPublicKey, out _);
            Assert.True(serverKey.VerifyData(
                ClassIslandV3Tests.PluginPayload(install.PluginId, install.Version, install.Sha256.Span),
                install.Signature.Span, HashAlgorithmName.SHA256));
        }

        // 在会话内下载插件包，内容与哈希一致；没有会话时不能下载。
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await _factory.CreateClient().GetAsync(install.DownloadPath, Ct)).StatusCode);
        var download = await client.GetAsync(install.DownloadPath);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal(ClientPackageBytes, await download.Content.ReadAsByteArrayAsync(Ct));
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/v3/client/plugins/{ClientPluginId}/9.9.9.9")).StatusCode);

        // 客户端回报“等待重启”，重启后上报能力即视为已安装。
        await call.RequestStream.WriteAsync(new ClientMessage
        {
            PluginResult = new PluginOperationResult
            {
                RequestId = install.RequestId, PluginId = ClientPluginId, Version = ClientPluginVersion,
                Status = PluginOperationStatus.PendingRestart,
            },
        }, Ct);
        await WaitForStateAsync(clientId, "PendingRestart");
        await call.RequestStream.WriteAsync(new ClientMessage
        {
            Capabilities = new CapabilitiesUpdate
            {
                Capabilities = { "notify", "plugin.install", $"plugin:{ClientPluginId}@{ClientPluginVersion}" },
            },
        }, Ct);
        await WaitForStateAsync(clientId, "Installed");

        var effective = (await _root.GetFromJsonAsync<JsonArray>(
            $"/api/v1/classisland/client-plugins/assignments?clientId={clientId}", Json, Ct))!;
        Assert.True(Assert.Single(effective)!["inherited"]!.GetValue<bool>());

        // 取消分配：客户端收到卸载指令，回报已完成后记录被清除。
        Assert.Equal(HttpStatusCode.NoContent,
            (await _root.DeleteAsync($"/api/v1/classisland/client-plugins/assignments/{assignmentId}", Ct)).StatusCode);
        var uninstall = (await NextOfAsync(call, ServerMessage.BodyOneofCase.UninstallPlugin)).UninstallPlugin;
        Assert.Equal(ClientPluginId, uninstall.PluginId);
        await WaitForStateAsync(clientId, "Uninstalling");
        await call.RequestStream.WriteAsync(new ClientMessage
        {
            PluginResult = new PluginOperationResult
            {
                RequestId = uninstall.RequestId, PluginId = ClientPluginId,
                Status = PluginOperationStatus.AlreadyDone,
            },
        }, Ct);
        await WaitUntilAsync(async () => (await GetInstallationsAsync(clientId)).Count == 0);
    }

    [Fact]
    public async Task ReportsDeclinedInstallAndRetriesOnSync()
    {
        using var client = new V3Client(_channel, _factory);
        var code = await _factory.WithScopeAsync(async services =>
            (await services.GetRequiredService<EnrollmentCodeService>()
                .CreateAsync(OrgNode.RootId, false, cancellationToken: Ct)).Code);
        await client.RegisterAsync(code);
        await client.OpenSessionAsync();
        using var call = client.Connect();
        await NextAsync(call);
        var clientId = (await GetClientIdAsync(client.Cuid))!.Value;

        Assert.Equal(HttpStatusCode.Created, (await _root.PostAsJsonAsync(
            "/api/v1/classisland/client-plugins/assignments",
            new { pluginId = ClientPluginId, targetType = "Client", targetId = clientId }, Json, Ct)).StatusCode);
        var install = (await NextOfAsync(call, ServerMessage.BodyOneofCase.InstallPlugin)).InstallPlugin;
        await call.RequestStream.WriteAsync(new ClientMessage
        {
            PluginResult = new PluginOperationResult
            {
                RequestId = install.RequestId, PluginId = ClientPluginId, Status = PluginOperationStatus.Declined,
                Message = "本地管理员拒绝了安装",
            },
        }, Ct);
        await WaitForStateAsync(clientId, "Declined");
        var declined = Assert.Single(await GetInstallationsAsync(clientId))!;
        Assert.Equal("本地管理员拒绝了安装", declined["message"]!.GetValue<string>());

        // 过期请求 ID 的结果被忽略；重新推送后发出新的指令。
        Assert.Equal(HttpStatusCode.Accepted, (await _root.PostAsync(
            $"/api/v1/classisland/client-plugins/clients/{clientId}/sync", null, Ct)).StatusCode);
        var retry = (await NextOfAsync(call, ServerMessage.BodyOneofCase.InstallPlugin)).InstallPlugin;
        Assert.NotEqual(install.RequestId, retry.RequestId);
        await WaitForStateAsync(clientId, "Sent");
    }

    private async Task<Guid?> GetClientIdAsync(Guid cuid) =>
        await _factory.WithScopeAsync(async services =>
            (await services.GetRequiredService<Aglaea.PluginSdk.Clients.IClientDirectory>()
                .GetByCuidAsync(cuid, Ct))?.ClientId);

    private async Task<JsonArray> GetInstallationsAsync(Guid clientId) =>
        (await _root.GetFromJsonAsync<JsonArray>(
            $"/api/v1/classisland/client-plugins/installations?clientId={clientId}", Json, Ct))!;

    private Task WaitForStateAsync(Guid clientId, string state) =>
        WaitUntilAsync(async () =>
            (await GetInstallationsAsync(clientId)).Any(i => i!["state"]!.GetValue<string>() == state));

    private static async Task<ServerMessage> NextAsync(AsyncDuplexStreamingCall<ClientMessage, ServerMessage> call)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        Assert.True(await call.ResponseStream.MoveNext(timeout.Token));
        return call.ResponseStream.Current;
    }

    private static async Task<ServerMessage> NextOfAsync(AsyncDuplexStreamingCall<ClientMessage, ServerMessage> call,
        ServerMessage.BodyOneofCase kind)
    {
        while (true)
        {
            var message = await NextAsync(call);
            if (message.BodyCase == kind)
            {
                return message;
            }
        }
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
}
