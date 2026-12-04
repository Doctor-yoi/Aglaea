using Aglaea.Kernel.Organization;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Clients;
using Aglaea.Testing;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Kernel.Tests.Clients;

public sealed class ClientRegistryTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Binding = "classisland-v3";

    private ClientTestContext _ctx = null!;
    private Guid _classId;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _ctx = await ClientTestContext.CreateAsync(postgres);
        _classId = (await _ctx.NewOrgService().CreateAsync(OrgNode.RootId, "1班", OrgNodeKinds.Class,
            cancellationToken: Ct)).Id;
    }

    public async ValueTask DisposeAsync() => await _ctx.DisposeAsync();

    private async Task<string> CreateCodeAsync(bool requiresApproval = false, int? maxUses = null) =>
        (await _ctx.NewEnrollmentCodeService().CreateAsync(_classId, requiresApproval, maxUses: maxUses,
            cancellationToken: Ct)).Code;

    private Task<ClientRegistrationResult> RegisterAsync(Guid cuid, string? code = null, ClientInfo? info = null,
        IReadOnlyCollection<string>? capabilities = null) =>
        _ctx.NewRegistry().RegisterAsync(
            new ClientRegistrationRequest(Binding, cuid, code, "10.0.0.8", info, capabilities), Ct);

    private Task<Kernel.Clients.Client> LoadAsync(Guid cuid) =>
        _ctx.NewDb().Clients.AsNoTracking().SingleAsync(c => c.Cuid == cuid, Ct);

    [Fact]
    public async Task RegistersWithEnrollmentCodeIntoItsNode()
    {
        var code = await CreateCodeAsync();
        var cuid = Guid.NewGuid();

        var result = await RegisterAsync(cuid, code, capabilities: ["notify", " restart ", "notify", ""]);

        Assert.True(result.IsNew);
        Assert.Equal(ClientApprovalState.Approved, result.ApprovalState);
        var client = await LoadAsync(cuid);
        Assert.Equal(result.ClientId, client.Id);
        Assert.Equal(_classId, client.OrgNodeId);
        Assert.Equal(Binding, client.BindingId);
        Assert.Equal("10.0.0.8", client.LastIp);
        Assert.Equal(_ctx.Time.Now, client.RegisteredAt);
        Assert.NotNull(client.EnrollmentCodeId);
        Assert.Equal(["notify", "restart"], client.Capabilities);
        var redeemed = await _ctx.NewDb().EnrollmentCodes.SingleAsync(c => c.Id == client.EnrollmentCodeId, Ct);
        Assert.Equal(1, redeemed.UsedCount);
        var registered = Assert.Single(_ctx.Events.Events);
        Assert.Equal(new ClientEvent(ClientEventKind.Registered, client.Id, cuid, _classId), registered);
    }

    [Fact]
    public async Task CodeRequiringApprovalRegistersPendingClient()
    {
        var cuid = Guid.NewGuid();

        var result = await RegisterAsync(cuid, await CreateCodeAsync(requiresApproval: true));

        Assert.Equal(ClientApprovalState.Pending, result.ApprovalState);
        var error = await Assert.ThrowsAsync<DomainException>(() =>
            _ctx.NewRegistry().OpenSessionAsync(Binding, cuid, null, Ct));
        Assert.Equal("client_pending_approval", error.Code);
        Assert.False(_ctx.Sessions.IsOnline(cuid));
    }

    [Fact]
    public async Task RegistrationWithoutCodeFollowsServerSettings()
    {
        var pending = await RegisterAsync(Guid.NewGuid());
        Assert.Equal(ClientApprovalState.Pending, pending.ApprovalState);
        Assert.Equal(OrgNode.RootId, (await _ctx.NewClientService().GetAsync(pending.ClientId, Ct)).OrgNodeId);

        _ctx.Settings.AutoApproveWithoutCode = true;
        Assert.Equal(ClientApprovalState.Approved, (await RegisterAsync(Guid.NewGuid())).ApprovalState);

        _ctx.Settings.AllowRegistrationWithoutCode = false;
        var error = await Assert.ThrowsAsync<DomainException>(() => RegisterAsync(Guid.NewGuid()));
        Assert.Equal("enrollment_code_required", error.Code);
    }

    [Fact]
    public async Task InvalidCodeDoesNotRegister()
    {
        var cuid = Guid.NewGuid();

        var error = await Assert.ThrowsAsync<DomainException>(() => RegisterAsync(cuid, "ZZZZ-ZZZZ"));

        Assert.Equal("enrollment_code_invalid", error.Code);
        Assert.False(await _ctx.NewDb().Clients.AnyAsync(Ct));
        Assert.Empty(_ctx.Events.Events);
    }

    [Theory]
    [InlineData("", "client_binding_invalid")]
    [InlineData("   ", "client_binding_invalid")]
    public async Task RejectsInvalidBinding(string binding, string expectedCode)
    {
        var error = await Assert.ThrowsAsync<DomainException>(() =>
            _ctx.NewRegistry().RegisterAsync(new ClientRegistrationRequest(binding, Guid.NewGuid()), Ct));
        Assert.Equal(expectedCode, error.Code);
    }

    [Fact]
    public async Task RejectsEmptyCuid()
    {
        var error = await Assert.ThrowsAsync<DomainException>(() => RegisterAsync(Guid.Empty));
        Assert.Equal("client_cuid_invalid", error.Code);
    }

    [Fact]
    public async Task RegisteringAgainUpdatesInfoWithoutChangingNodeOrApproval()
    {
        var cuid = Guid.NewGuid();
        var first = await RegisterAsync(cuid, await CreateCodeAsync(requiresApproval: true));
        var otherCode = await CreateCodeAsync();
        _ctx.Time.Advance(TimeSpan.FromHours(1));
        _ctx.Events.Clear();

        var info = new ClientInfo { ClientVersion = "2.1.0.0", ComputerName = "CLASS-01", MachineSerial = "PF2ABC12" };
        var second = await RegisterAsync(cuid, otherCode, info, ["notify"]);

        Assert.False(second.IsNew);
        Assert.Equal(first.ClientId, second.ClientId);
        Assert.Equal(ClientApprovalState.Pending, second.ApprovalState);
        var client = await LoadAsync(cuid);
        Assert.Equal(_classId, client.OrgNodeId);
        Assert.Equal("2.1.0.0", client.ClientVersion);
        Assert.Equal("CLASS-01", client.ComputerName);
        Assert.NotNull(client.HardwareFingerprint);
        Assert.Equal(_ctx.Time.Now, client.LastSeenAt);
        Assert.Equal(["notify"], client.Capabilities);
        // 已注册的客户端再次注册不会消耗注册码。
        Assert.Equal(0, (await _ctx.NewDb().EnrollmentCodes.SingleAsync(c => c.Code == otherCode, Ct)).UsedCount);
        Assert.Equal([ClientEventKind.Updated], _ctx.Events.Kinds());
    }

    [Fact]
    public async Task ConcurrentRegistrationCreatesOneClientAndUsesCodeOnce()
    {
        var code = await CreateCodeAsync();
        var cuid = Guid.NewGuid();

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => RegisterAsync(cuid, code))));

        Assert.Single(results.Select(r => r.ClientId).Distinct());
        Assert.Single(results, r => r.IsNew);
        Assert.Equal(1, await _ctx.NewDb().Clients.CountAsync(Ct));
        Assert.Equal(1, (await _ctx.NewDb().EnrollmentCodes.SingleAsync(c => c.Code == code, Ct)).UsedCount);
    }

    [Fact]
    public async Task StoresClientInfoAsJson()
    {
        var cuid = Guid.NewGuid();
        var info = new ClientInfo
        {
            ClientVersion = "2.1.0.0",
            OsDescription = "Microsoft Windows 10.0.19045",
            BootTime = new DateTimeOffset(2026, 9, 1, 7, 30, 0, TimeSpan.Zero),
            MemoryBytes = 8L * 1024 * 1024 * 1024,
            NetworkInterfaces = [new NetworkInterfaceInfo("以太网", "00-11-22-33-44-55", ["10.0.0.8", "fe80::1"])],
            Displays = [new DisplayInfo("DELL", 1920, 1080, 1.25, true)],
        };

        await RegisterAsync(cuid, info: info);

        var stored = (await LoadAsync(cuid)).Info;
        Assert.NotNull(stored);
        Assert.Equal(info.OsDescription, stored.OsDescription);
        Assert.Equal(info.BootTime, stored.BootTime);
        Assert.Equal(info.MemoryBytes, stored.MemoryBytes);
        var nic = Assert.Single(stored.NetworkInterfaces);
        Assert.Equal("00-11-22-33-44-55", nic.MacAddress);
        Assert.Equal(["10.0.0.8", "fe80::1"], nic.IpAddresses);
        Assert.Equal(info.Displays[0], Assert.Single(stored.Displays));

        await _ctx.NewRegistry().UpdateInfoAsync(cuid, info with { ComputerName = "CLASS-02" }, Ct);
        Assert.Equal("CLASS-02", (await LoadAsync(cuid)).ComputerName);
    }

    [Fact]
    public async Task OpeningSessionMakesClientOnlineAndReplacesPreviousSession()
    {
        var cuid = Guid.NewGuid();
        var clientId = (await RegisterAsync(cuid, await CreateCodeAsync())).ClientId;
        _ctx.Events.Clear();

        var first = await _ctx.NewRegistry().OpenSessionAsync(Binding, cuid, "10.0.0.9", Ct);
        Assert.True(_ctx.Sessions.IsOnline(cuid));
        Assert.Equal(clientId, first.ClientId);
        Assert.Equal("10.0.0.9", (await LoadAsync(cuid)).LastIp);

        var second = await _ctx.NewRegistry().OpenSessionAsync(Binding, cuid, null, Ct);

        Assert.NotEqual(first.SessionId, second.SessionId);
        Assert.False(_ctx.Sessions.Heartbeat(first.SessionId));
        Assert.True(_ctx.Sessions.Heartbeat(second.SessionId));
        Assert.Equal(1, _ctx.Sessions.Count);
        Assert.Equal(
            [
                new ClientEvent(ClientEventKind.Online, clientId, cuid, _classId, first.SessionId),
                new ClientEvent(ClientEventKind.Offline, clientId, cuid, _classId, first.SessionId),
                new ClientEvent(ClientEventKind.Online, clientId, cuid, _classId, second.SessionId),
            ],
            _ctx.Events.Events);
    }

    [Fact]
    public async Task OpeningSessionForUnknownOrRejectedClientFails()
    {
        var unknown = await Assert.ThrowsAsync<DomainException>(() =>
            _ctx.NewRegistry().OpenSessionAsync(Binding, Guid.NewGuid(), null, Ct));
        Assert.Equal("client_not_registered", unknown.Code);

        var cuid = Guid.NewGuid();
        var clientId = (await RegisterAsync(cuid, await CreateCodeAsync())).ClientId;
        await _ctx.NewClientService().SetApprovalStateAsync(clientId, ClientApprovalState.Rejected, Ct);
        var rejected = await Assert.ThrowsAsync<DomainException>(() =>
            _ctx.NewRegistry().OpenSessionAsync(Binding, cuid, null, Ct));
        Assert.Equal("client_rejected", rejected.Code);
    }

    [Fact]
    public async Task ClosingSessionRecordsLastHeartbeat()
    {
        var cuid = Guid.NewGuid();
        await RegisterAsync(cuid, await CreateCodeAsync());
        var session = await _ctx.NewRegistry().OpenSessionAsync(Binding, cuid, null, Ct);
        _ctx.Time.Advance(TimeSpan.FromSeconds(30));
        Assert.True(_ctx.NewRegistry().Heartbeat(session.SessionId));
        var lastHeartbeat = _ctx.Time.Now;
        _ctx.Time.Advance(TimeSpan.FromSeconds(10));
        _ctx.Events.Clear();

        await _ctx.NewRegistry().CloseSessionAsync(session.SessionId, Ct);
        await _ctx.NewRegistry().CloseSessionAsync(session.SessionId, Ct);

        Assert.False(_ctx.Sessions.IsOnline(cuid));
        Assert.Equal(lastHeartbeat, (await LoadAsync(cuid)).LastSeenAt);
        Assert.Equal([ClientEventKind.Offline], _ctx.Events.Kinds());
    }

    [Fact]
    public async Task SessionsWithoutHeartbeatExpire()
    {
        var active = Guid.NewGuid();
        var silent = Guid.NewGuid();
        var code = await CreateCodeAsync();
        await RegisterAsync(active, code);
        await RegisterAsync(silent, code);
        var activeSession = await _ctx.NewRegistry().OpenSessionAsync(Binding, active, null, Ct);
        var silentSession = await _ctx.NewRegistry().OpenSessionAsync(Binding, silent, null, Ct);
        var silentLastSeen = _ctx.Time.Now;
        _ctx.Events.Clear();

        _ctx.Time.Advance(TimeSpan.FromMinutes(1.5));
        Assert.True(_ctx.Sessions.Heartbeat(activeSession.SessionId));
        _ctx.Time.Advance(TimeSpan.FromMinutes(1));

        // 已超时但尚未清理的会话不能通过心跳续期。
        Assert.False(_ctx.Sessions.Heartbeat(silentSession.SessionId));
        Assert.Equal(1, await _ctx.NewRegistry().CloseExpiredSessionsAsync(Ct));

        Assert.True(_ctx.Sessions.IsOnline(active));
        Assert.False(_ctx.Sessions.IsOnline(silent));
        Assert.Equal(silentLastSeen, (await LoadAsync(silent)).LastSeenAt);
        var offline = Assert.Single(_ctx.Events.Events);
        Assert.Equal(ClientEventKind.Offline, offline.Kind);
        Assert.Equal(silentSession.SessionId, offline.SessionId);
    }

    [Fact]
    public async Task FlushingLastSeenNeverMovesBackwards()
    {
        var cuid = Guid.NewGuid();
        await RegisterAsync(cuid, await CreateCodeAsync());
        var session = await _ctx.NewRegistry().OpenSessionAsync(Binding, cuid, null, Ct);
        _ctx.Time.Advance(TimeSpan.FromSeconds(40));
        _ctx.Sessions.Heartbeat(session.SessionId);

        await _ctx.NewRegistry().FlushLastSeenAsync(Ct);
        Assert.Equal(_ctx.Time.Now, (await LoadAsync(cuid)).LastSeenAt);

        // 客户端在另一处重新注册，数据库中的时间晚于会话心跳，刷新时不应被覆盖。
        _ctx.Time.Advance(TimeSpan.FromSeconds(20));
        await RegisterAsync(cuid);
        var registeredAt = _ctx.Time.Now;
        await _ctx.NewRegistry().FlushLastSeenAsync(Ct);
        Assert.Equal(registeredAt, (await LoadAsync(cuid)).LastSeenAt);
    }

    [Fact]
    public async Task UpdatingCapabilitiesPublishesOnlyWhenChanged()
    {
        var cuid = Guid.NewGuid();
        await RegisterAsync(cuid, capabilities: ["notify"]);
        _ctx.Events.Clear();

        await _ctx.NewRegistry().UpdateCapabilitiesAsync(cuid, ["notify"], Ct);
        await _ctx.NewRegistry().UpdateCapabilitiesAsync(cuid, ["screenshot", "notify", "screenshot"], Ct);

        Assert.Equal(["notify", "screenshot"], (await LoadAsync(cuid)).Capabilities);
        Assert.Equal([ClientEventKind.Updated], _ctx.Events.Kinds());

        var error = await Assert.ThrowsAsync<DomainException>(() =>
            _ctx.NewRegistry().UpdateCapabilitiesAsync(Guid.NewGuid(), ["notify"], Ct));
        Assert.Equal("client_not_registered", error.Code);
    }

    [Fact]
    public async Task UnregisteringRemovesClientAndClosesSession()
    {
        var cuid = Guid.NewGuid();
        await RegisterAsync(cuid, await CreateCodeAsync());
        await _ctx.NewRegistry().OpenSessionAsync(Binding, cuid, null, Ct);
        _ctx.Events.Clear();

        await _ctx.NewRegistry().UnregisterAsync(cuid, Ct);
        await _ctx.NewRegistry().UnregisterAsync(cuid, Ct);

        Assert.False(await _ctx.NewDb().Clients.AnyAsync(Ct));
        Assert.False(_ctx.Sessions.IsOnline(cuid));
        Assert.Equal([ClientEventKind.Offline, ClientEventKind.Removed], _ctx.Events.Kinds());
    }
}
