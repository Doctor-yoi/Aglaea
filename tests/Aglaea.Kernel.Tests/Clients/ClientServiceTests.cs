using Aglaea.Kernel.Clients;
using Aglaea.Kernel.Organization;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Clients;
using Aglaea.Testing;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Kernel.Tests.Clients;

public sealed class ClientServiceTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Binding = "classisland-v3";

    private ClientTestContext _ctx = null!;
    private OrgNode _grade = null!;
    private OrgNode _class1 = null!;
    private OrgNode _class2 = null!;
    private OrgNode _otherGrade = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _ctx = await ClientTestContext.CreateAsync(postgres);
        var org = _ctx.NewOrgService();
        _grade = await org.CreateAsync(OrgNode.RootId, "高一", OrgNodeKinds.Grade, cancellationToken: Ct);
        _class1 = await org.CreateAsync(_grade.Id, "1班", OrgNodeKinds.Class, cancellationToken: Ct);
        _class2 = await org.CreateAsync(_grade.Id, "2班", OrgNodeKinds.Class, cancellationToken: Ct);
        _otherGrade = await org.CreateAsync(OrgNode.RootId, "高二", OrgNodeKinds.Grade, cancellationToken: Ct);
    }

    public async ValueTask DisposeAsync() => await _ctx.DisposeAsync();

    private async Task<Client> AddClientAsync(OrgNode node, string computerName, bool requiresApproval = false,
        string? serial = null, string[]? capabilities = null, string ip = "10.0.0.1")
    {
        var code = await _ctx.NewEnrollmentCodeService().CreateAsync(node.Id, requiresApproval, cancellationToken: Ct);
        var cuid = Guid.NewGuid();
        var result = await _ctx.NewRegistry().RegisterAsync(new ClientRegistrationRequest(Binding, cuid, code.Code, ip,
            new ClientInfo { ComputerName = computerName, MachineSerial = serial }, capabilities), Ct);
        return await _ctx.NewClientService().GetAsync(result.ClientId, Ct);
    }

    private Task<ClientSessionHandle> GoOnlineAsync(Client client) =>
        _ctx.NewRegistry().OpenSessionAsync(Binding, client.Cuid, null, Ct);

    private async Task<List<string?>> QueryNamesAsync(ClientQuery query) =>
        (await _ctx.NewClientService().QueryAsync(query, Ct)).Items.Select(c => c.ComputerName).ToList();

    [Fact]
    public async Task QueriesClientsWithinScopeAndFilters()
    {
        var a = await AddClientAsync(_class1, "CLASS1-A", capabilities: ["notify", "screenshot"], ip: "10.1.0.5");
        await AddClientAsync(_class1, "CLASS1-B", requiresApproval: true);
        var c = await AddClientAsync(_class2, "CLASS2-A", capabilities: ["notify"]);
        await AddClientAsync(_otherGrade, "G2-A");
        await GoOnlineAsync(a);
        await GoOnlineAsync(c);

        Assert.Equal(["CLASS1-A", "CLASS1-B", "CLASS2-A", "G2-A"], await QueryNamesAsync(new ClientQuery()));
        Assert.Equal(["CLASS1-A", "CLASS1-B", "CLASS2-A"],
            await QueryNamesAsync(new ClientQuery(PermittedPaths: [_grade.Path])));
        Assert.Equal(["CLASS1-A", "CLASS1-B", "G2-A"],
            await QueryNamesAsync(new ClientQuery(PermittedPaths: [_class1.Path, _otherGrade.Path])));
        Assert.Empty(await QueryNamesAsync(new ClientQuery(PermittedPaths: [])));
        Assert.Equal(["CLASS1-A", "CLASS1-B"], await QueryNamesAsync(new ClientQuery(OrgNodeId: _class1.Id)));
        Assert.Empty(await QueryNamesAsync(new ClientQuery(OrgNodeId: _grade.Id, IncludeDescendants: false)));
        // 指定的节点在授权范围之外时不返回任何客户端。
        Assert.Empty(await QueryNamesAsync(new ClientQuery(PermittedPaths: [_class2.Path], OrgNodeId: _class1.Id)));

        Assert.Equal(["CLASS1-A", "CLASS1-B"], await QueryNamesAsync(new ClientQuery(Search: "class1")));
        Assert.Equal(["CLASS1-A"], await QueryNamesAsync(new ClientQuery(Search: "10.1.")));
        Assert.Equal(["CLASS1-A"], await QueryNamesAsync(new ClientQuery(Search: a.Cuid.ToString())));
        Assert.Empty(await QueryNamesAsync(new ClientQuery(Search: "%")));
        Assert.Equal(["CLASS1-B"],
            await QueryNamesAsync(new ClientQuery(ApprovalState: ClientApprovalState.Pending)));
        Assert.Equal(["CLASS1-A", "CLASS2-A"], await QueryNamesAsync(new ClientQuery(Online: true)));
        Assert.Equal(["CLASS1-B", "G2-A"], await QueryNamesAsync(new ClientQuery(Online: false)));
        Assert.Equal(["CLASS1-A"], await QueryNamesAsync(new ClientQuery(Capability: "screenshot")));

        var page = await _ctx.NewClientService().QueryAsync(new ClientQuery(Offset: 1, Limit: 2), Ct);
        Assert.Equal(4, page.Total);
        Assert.Equal(["CLASS1-B", "CLASS2-A"], page.Items.Select(i => i.ComputerName));
    }

    [Theory]
    [InlineData(-1, 10)]
    [InlineData(0, 0)]
    [InlineData(0, ClientService.MaxPageSize + 1)]
    public async Task RejectsInvalidPaging(int offset, int limit)
    {
        var error = await Assert.ThrowsAsync<DomainException>(() =>
            _ctx.NewClientService().QueryAsync(new ClientQuery(Offset: offset, Limit: limit), Ct));
        Assert.Equal("client_query_invalid", error.Code);
    }

    [Fact]
    public async Task QueryingUnknownNodeFails()
    {
        var error = await Assert.ThrowsAsync<DomainException>(() =>
            _ctx.NewClientService().QueryAsync(new ClientQuery(OrgNodeId: Guid.NewGuid()), Ct));
        Assert.Equal("org_node_not_found", error.Code);
    }

    [Fact]
    public async Task UpdatesDisplayNameAndNote()
    {
        var client = await AddClientAsync(_class1, "CLASS1-A");
        _ctx.Events.Clear();

        var updated = await _ctx.NewClientService().UpdateAsync(client.Id, " 讲台电脑 ", "  ", Ct);

        Assert.Equal("讲台电脑", updated.DisplayName);
        Assert.Null(updated.Note);
        Assert.Equal([ClientEventKind.Updated], _ctx.Events.Kinds());
        var error = await Assert.ThrowsAsync<DomainException>(() =>
            _ctx.NewClientService().UpdateAsync(client.Id, new string('a', Client.MaxDisplayNameLength + 1), null, Ct));
        Assert.Equal("client_display_name_invalid", error.Code);
        var missing = await Assert.ThrowsAsync<DomainException>(() =>
            _ctx.NewClientService().UpdateAsync(Guid.NewGuid(), null, null, Ct));
        Assert.Equal("client_not_found", missing.Code);
    }

    [Fact]
    public async Task ApprovingAndRejectingClients()
    {
        var client = await AddClientAsync(_class1, "CLASS1-A", requiresApproval: true);
        var service = _ctx.NewClientService();
        _ctx.Events.Clear();

        await service.SetApprovalStateAsync(client.Id, ClientApprovalState.Approved, Ct);
        await service.SetApprovalStateAsync(client.Id, ClientApprovalState.Approved, Ct);
        var session = await GoOnlineAsync(client);
        await service.SetApprovalStateAsync(client.Id, ClientApprovalState.Rejected, Ct);

        Assert.False(_ctx.Sessions.IsOnline(client.Cuid));
        Assert.False(_ctx.Sessions.Heartbeat(session.SessionId));
        Assert.Equal(ClientApprovalState.Rejected, (await service.GetAsync(client.Id, Ct)).ApprovalState);
        Assert.Equal(
            [ClientEventKind.ApprovalChanged, ClientEventKind.Online, ClientEventKind.Offline, ClientEventKind.ApprovalChanged],
            _ctx.Events.Kinds());
        var error = await Assert.ThrowsAsync<DomainException>(() =>
            service.SetApprovalStateAsync(client.Id, ClientApprovalState.Pending, Ct));
        Assert.Equal("client_approval_state_invalid", error.Code);
    }

    [Fact]
    public async Task MovingClientUpdatesOnlineSession()
    {
        var client = await AddClientAsync(_class1, "CLASS1-A");
        await GoOnlineAsync(client);
        _ctx.Events.Clear();

        await _ctx.NewClientService().MoveAsync(client.Id, _class2.Id, Ct);

        Assert.Equal(_class2.Id, (await _ctx.NewClientService().GetAsync(client.Id, Ct)).OrgNodeId);
        Assert.Equal(_class2.Id, _ctx.Sessions.GetByCuid(client.Cuid)!.OrgNodeId);
        var moved = Assert.Single(_ctx.Events.Events);
        Assert.Equal(new ClientEvent(ClientEventKind.Moved, client.Id, client.Cuid, _class2.Id,
            PreviousOrgNodeId: _class1.Id), moved);

        var error = await Assert.ThrowsAsync<DomainException>(() =>
            _ctx.NewClientService().MoveAsync(client.Id, Guid.NewGuid(), Ct));
        Assert.Equal("org_node_not_found", error.Code);
    }

    [Fact]
    public async Task DeletingClientClosesSession()
    {
        var client = await AddClientAsync(_class1, "CLASS1-A");
        await GoOnlineAsync(client);
        _ctx.Events.Clear();

        await _ctx.NewClientService().DeleteAsync(client.Id, Ct);

        Assert.False(await _ctx.NewDb().Clients.AnyAsync(Ct));
        Assert.False(_ctx.Sessions.IsOnline(client.Cuid));
        Assert.Equal([ClientEventKind.Offline, ClientEventKind.Removed], _ctx.Events.Kinds());
    }

    [Fact]
    public async Task NodeWithClientsCannotBeDeleted()
    {
        await AddClientAsync(_class1, "CLASS1-A");

        var error = await Assert.ThrowsAsync<DomainException>(() => _ctx.NewOrgService().DeleteAsync(_class1.Id, Ct));

        Assert.Equal("org_node_in_use", error.Code);
    }

    [Fact]
    public async Task MergesReinstalledClientIntoNewRecord()
    {
        var old = await AddClientAsync(_class1, "CLASS1-A", serial: "PF2ABC12");
        await _ctx.NewClientService().UpdateAsync(old.Id, "讲台电脑", "三楼东侧", Ct);
        var reinstalled = await AddClientAsync(_otherGrade, "CLASS1-A", requiresApproval: true, serial: " pf2abc12 ");
        await AddClientAsync(_class2, "OTHER", serial: "PF2XYZ99");
        await AddClientAsync(_class2, "NO-SERIAL");
        await GoOnlineAsync(old);

        var duplicates = await _ctx.NewClientService().GetSuspectedDuplicatesAsync(reinstalled.Id, Ct);
        Assert.Equal([old.Id], duplicates.Select(d => d.Id));
        var fingerprints = (await _ctx.NewClientService().QueryAsync(new ClientQuery(), Ct)).Items
            .Select(c => c.HardwareFingerprint);
        Assert.Equal([old.HardwareFingerprint!],
            await _ctx.NewClientService().FindDuplicatedFingerprintsAsync(fingerprints, Ct));
        _ctx.Events.Clear();

        var merged = await _ctx.NewClientService().MergeAsync(old.Id, reinstalled.Id, Ct);

        Assert.Equal(reinstalled.Id, merged.Id);
        Assert.Equal(_class1.Id, merged.OrgNodeId);
        Assert.Equal("讲台电脑", merged.DisplayName);
        Assert.Equal("三楼东侧", merged.Note);
        Assert.Equal(ClientApprovalState.Approved, merged.ApprovalState);
        Assert.False(await _ctx.NewDb().Clients.AnyAsync(c => c.Id == old.Id, Ct));
        Assert.False(_ctx.Sessions.IsOnline(old.Cuid));
        Assert.Equal([ClientEventKind.Offline, ClientEventKind.Merged, ClientEventKind.Updated], _ctx.Events.Kinds());
        var mergedEvent = _ctx.Events.Events.Single(e => e.Kind == ClientEventKind.Merged);
        Assert.Equal(reinstalled.Id, mergedEvent.MergedIntoClientId);
        Assert.Equal(_otherGrade.Id, mergedEvent.PreviousOrgNodeId);
        Assert.Empty(await _ctx.NewClientService().GetSuspectedDuplicatesAsync(reinstalled.Id, Ct));

        var self = await Assert.ThrowsAsync<DomainException>(() =>
            _ctx.NewClientService().MergeAsync(reinstalled.Id, reinstalled.Id, Ct));
        Assert.Equal("client_merge_same", self.Code);
    }

    [Fact]
    public async Task SummarizesClientsAndCapabilityCoverage()
    {
        var a = await AddClientAsync(_class1, "A", capabilities: ["notify", "screenshot"]);
        await AddClientAsync(_class1, "B", capabilities: ["notify"]);
        await AddClientAsync(_class2, "C", requiresApproval: true, capabilities: ["notify", "screenshot"]);
        var rejected = await AddClientAsync(_class2, "D", capabilities: ["notify"]);
        await _ctx.NewClientService().SetApprovalStateAsync(rejected.Id, ClientApprovalState.Rejected, Ct);
        await AddClientAsync(_otherGrade, "E", capabilities: ["notify"]);
        await GoOnlineAsync(a);

        var summary = await _ctx.NewClientService().GetSummaryAsync([_grade.Id, _class1.Id, _class2.Id], Ct);

        Assert.Equal(4, summary.Total);
        Assert.Equal(2, summary.Approved);
        Assert.Equal(1, summary.Pending);
        Assert.Equal(1, summary.Rejected);
        Assert.Equal(1, summary.Online);
        // 只统计已批准的客户端。
        Assert.Equal(new Dictionary<string, int> { ["notify"] = 2, ["screenshot"] = 1 }, summary.Capabilities);
    }
}
