using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Channels;
using Aglaea.Kernel.Access;
using Aglaea.Kernel.Organization;
using Aglaea.PluginSdk.Clients;
using Aglaea.Server.Clients;
using Aglaea.Server.Hosting;
using Aglaea.Server.Realtime;
using Aglaea.Server.Tests.Infrastructure;
using Aglaea.Testing;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using static Aglaea.Server.Tests.Infrastructure.AuthApi;

namespace Aglaea.Server.Tests;

public sealed class RealtimeTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly AglaeaServerFactory _factory = new(postgres);
    private readonly List<IAsyncDisposable> _disposables = [];
    private string _rootToken = null!;
    private HttpClient _root = null!;
    private OrgNode _class1 = null!;
    private OrgNode _class2 = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        using var client = _factory.CreateClient();
        _rootToken = (await SetupAsync(client)).AccessToken;
        _root = _factory.CreateClient(_rootToken);
        (_class1, _class2) = await _factory.WithScopeAsync(async services =>
        {
            var org = services.GetRequiredService<OrgService>();
            return (await org.CreateAsync(OrgNode.RootId, "1班", OrgNodeKinds.Class, cancellationToken: Ct),
                await org.CreateAsync(OrgNode.RootId, "2班", OrgNodeKinds.Class, cancellationToken: Ct));
        });
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var disposable in _disposables)
        {
            await disposable.DisposeAsync();
        }

        _root.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task<Listener> ConnectAsync(string? token, bool webSockets = false)
    {
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, RealtimeHostingExtensions.HubPath.TrimStart('/')), o =>
            {
                if (webSockets)
                {
                    // 模拟浏览器：WebSocket 连接通过查询参数传递访问令牌。
                    o.Transports = HttpTransportType.WebSockets;
                    o.SkipNegotiation = true;
                    o.WebSocketFactory = async (context, cancellationToken) =>
                    {
                        var uri = new UriBuilder(context.Uri) { Query = "access_token=" + Uri.EscapeDataString(token!) };
                        return await _factory.Server.CreateWebSocketClient().ConnectAsync(uri.Uri, cancellationToken);
                    };
                }
                else
                {
                    o.Transports = HttpTransportType.LongPolling;
                    o.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                    o.AccessTokenProvider = () => Task.FromResult(token);
                }
            })
            .Build();
        var listener = new Listener(connection);
        _disposables.Add(connection);
        await connection.StartAsync(Ct);
        await listener.Ready.WaitAsync(Timeout, Ct);
        return listener;
    }

    private async Task<(Guid UserId, string Token)> CreateUserAsync(string userName)
    {
        const string password = "user-password-1";
        var userId = await _factory.CreateUserAsync(userName, password);
        using var anonymous = _factory.CreateClient();
        return (userId, (await ReadTokensAsync(await LoginAsync(anonymous, userName, password))).AccessToken);
    }

    private Task<ClientRegistrationResult> RegisterAsync(OrgNode node) =>
        _factory.WithScopeAsync(async services =>
        {
            var code = await services.GetRequiredService<EnrollmentCodeService>()
                .CreateAsync(node.Id, requiresApproval: false, cancellationToken: Ct);
            return await services.GetRequiredService<IClientRegistry>().RegisterAsync(
                new ClientRegistrationRequest("classisland-v3", Guid.NewGuid(), code.Code), Ct);
        });

    private Task ValidateConnectionsAsync() =>
        _factory.Services.GetRequiredService<RealtimeConnectionValidator>().ValidateAllAsync(Ct);

    [Fact]
    public async Task ClientEventsReachOnlyUsersAllowedToSeeTheClient()
    {
        var (readerId, readerToken) = await CreateUserAsync("reader");
        await _factory.GrantAsync(readerId, _class1.Id, KernelPermissions.ClientsRead);
        var (_, nobodyToken) = await CreateUserAsync("nobody");
        var root = await ConnectAsync(_rootToken);
        var reader = await ConnectAsync(readerToken);
        var nobody = await ConnectAsync(nobodyToken);

        var inClass1 = await RegisterAsync(_class1);
        var rootEvent = await root.WaitForAsync("clients.registered", inClass1.ClientId);
        var readerEvent = await reader.WaitForAsync("clients.registered", inClass1.ClientId);
        Assert.Equal(_class1.Id, rootEvent.OrgNodeId);
        Assert.Equal(rootEvent, readerEvent);

        var inClass2 = await RegisterAsync(_class2);
        await root.WaitForAsync("clients.registered", inClass2.ClientId);
        // 同一连接上的事件按顺序到达：读者收到其后发生的 1 班事件时，必然已经收到（如果会收到的话）2 班的事件。
        await _root.PutAsJsonAsync($"/api/v1/clients/{inClass1.ClientId}", new UpdateClientRequest("讲台", null), Ct);
        await reader.WaitForAsync("clients.updated", inClass1.ClientId);

        Assert.DoesNotContain(reader.Received, e => e.ClientId == inClass2.ClientId);
        Assert.Empty(nobody.Received);
    }

    [Fact]
    public async Task MovedClientIsAnnouncedToViewersOfBothNodes()
    {
        var (readerId, readerToken) = await CreateUserAsync("reader");
        await _factory.GrantAsync(readerId, _class1.Id, KernelPermissions.ClientsRead);
        var client = await RegisterAsync(_class1);
        var reader = await ConnectAsync(readerToken);

        var response = await _root.PostAsJsonAsync($"/api/v1/clients/{client.ClientId}/move",
            new MoveClientRequest(_class2.Id), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var moved = await reader.WaitForAsync("clients.moved", client.ClientId);
        Assert.Equal(_class2.Id, moved.OrgNodeId);
        Assert.Equal(_class1.Id, moved.PreviousOrgNodeId);
    }

    [Fact]
    public async Task RejectsConnectionsWithoutValidToken()
    {
        var anonymous = await Assert.ThrowsAsync<HttpRequestException>(() => ConnectAsync(null));
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        var invalid = await Assert.ThrowsAsync<HttpRequestException>(() => ConnectAsync("not-a-token"));
        Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
    }

    [Fact]
    public async Task ConnectionsFollowPermissionChangesAndAreClosedWhenUserIsDisabled()
    {
        var (userId, token) = await CreateUserAsync("later");
        var listener = await ConnectAsync(token);

        await _factory.GrantAsync(userId, _class1.Id, KernelPermissions.ClientsRead);
        await ValidateConnectionsAsync();
        var client = await RegisterAsync(_class1);
        await listener.WaitForAsync("clients.registered", client.ClientId);

        Assert.Equal(HttpStatusCode.NoContent,
            (await _root.PostAsync($"/api/v1/users/{userId}/disable", null, Ct)).StatusCode);
        await ValidateConnectionsAsync();

        await listener.Closed.WaitAsync(Timeout, Ct);
        Assert.Equal(0, _factory.Services.GetRequiredService<RealtimeConnections>().Count);
    }

    [Fact]
    public async Task WebSocketConnectionsAuthenticateWithQueryToken()
    {
        var root = await ConnectAsync(_rootToken, webSockets: true);

        var client = await RegisterAsync(_class2);

        await root.WaitForAsync("clients.registered", client.ClientId);
    }

    private sealed record Envelope(string Type, JsonElement Data);

    private sealed record Received(string Type, ClientRealtimeEventData Data)
    {
        public Guid ClientId => Data.ClientId;
    }

    private sealed class Listener
    {
        private readonly Channel<Received> _channel = Channel.CreateUnbounded<Received>();
        private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Listener(HubConnection connection)
        {
            connection.On<Envelope>(RealtimeHub.EventMethod, e =>
            {
                var data = e.Data.Deserialize<ClientRealtimeEventData>(JsonSerializerOptions.Web)!;
                var received = new Received(e.Type, data);
                lock (Received)
                {
                    Received.Add(received);
                }

                _channel.Writer.TryWrite(received);
            });
            connection.On(RealtimeHub.ReadyMethod, () => _ready.TrySetResult());
            connection.Closed += _ =>
            {
                _closed.TrySetResult();
                return Task.CompletedTask;
            };
        }

        public List<Received> Received { get; } = [];

        public Task Closed => _closed.Task;

        public Task Ready => _ready.Task;

        public async Task<ClientRealtimeEventData> WaitForAsync(string type, Guid clientId)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
            timeout.CancelAfter(Timeout);
            while (true)
            {
                var received = await _channel.Reader.ReadAsync(timeout.Token);
                if (received.Type == type && received.ClientId == clientId)
                {
                    return received.Data;
                }
            }
        }
    }
}
