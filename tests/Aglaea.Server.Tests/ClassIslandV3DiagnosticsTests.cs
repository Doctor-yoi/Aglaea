using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Aglaea.Kernel.Clients;
using Aglaea.Kernel.Organization;
using Aglaea.Plugins.ClassIsland.V3.Protocol;
using Aglaea.Server.Tests.Infrastructure;
using Aglaea.Testing;
using ClassIsland.Shared.Protobuf.Command;
using ClassIsland.Shared.Protobuf.Enum;
using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.Extensions.DependencyInjection;
using static Aglaea.Server.Tests.Infrastructure.AuthApi;
using V3Client = Aglaea.Server.Tests.ClassIslandV3Tests.V3Client;

namespace Aglaea.Server.Tests;

/// <summary>
/// 通过 v3 连接的客户端拉取诊断信息。
/// </summary>
public sealed class ClassIslandV3DiagnosticsTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly AglaeaServerFactory _factory = new(postgres, AglaeaServerFactory.ServerBuiltinPluginsPath);
    private HttpClient _root = null!;
    private GrpcChannel _channel = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        using var client = _factory.CreateClient();
        _root = _factory.CreateClient((await SetupAsync(client)).AccessToken);
        _channel = GrpcChannel.ForAddress(_factory.Server.BaseAddress,
            new GrpcChannelOptions { HttpHandler = _factory.Server.CreateHandler() });
    }

    public async ValueTask DisposeAsync()
    {
        _channel.Dispose();
        _root.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task PullsConfigOverStream()
    {
        using var client = new V3Client(_channel, _factory);
        var code = await _factory.WithScopeAsync(async services =>
            (await services.GetRequiredService<EnrollmentCodeService>()
                .CreateAsync(OrgNode.RootId, false, cancellationToken: Ct)).Code);
        await client.RegisterAsync(code);
        await client.OpenSessionAsync();
        using var call = client.Connect();
        Assert.True(await call.ResponseStream.MoveNext(Ct));
        await call.RequestStream.WriteAsync(new ClientMessage
        {
            Capabilities = new CapabilitiesUpdate { Capabilities = { "plugin.install", "config.pull.appsettings" } },
        }, Ct);
        var clientId = await _factory.WithScopeAsync(async services =>
            (await services.GetRequiredService<Aglaea.PluginSdk.Clients.IClientDirectory>()
                .GetByCuidAsync(client.Cuid, Ct))!.ClientId);
        await Task.Delay(300, Ct);

        var pull = _root.PostAsJsonAsync($"/api/v1/classisland/diagnostics/clients/{clientId}/snapshots",
            new { types = new[] { "AppSettings" } }, Ct);

        Command? command = null;
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct))
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            while (await call.ResponseStream.MoveNext(timeout.Token))
            {
                if (call.ResponseStream.Current.Command is { Type: (int)CommandTypes.GetClientConfig } c)
                {
                    command = c;
                    break;
                }
            }
        }

        Assert.NotNull(command);
        var request = GetClientConfig.Parser.ParseFrom(command.Payload);
        await call.RequestStream.WriteAsync(new ClientMessage
        {
            ConfigUpload = new ConfigUpload { RequestId = request.RequestGuid, Payload = "{\"Theme\":1}" },
        }, Ct);

        var response = await pull;
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.Contains("Saved", body);
    }
}
