using Aglaea.Kernel.Clients;
using Aglaea.Kernel.Organization;
using Aglaea.PluginSdk.Clients;
using Aglaea.Testing;

namespace Aglaea.Kernel.Tests.Clients;

public sealed class ClientDirectoryTests(PostgresFixture postgres) : IAsyncLifetime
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

    private IClientDirectory NewDirectory() => new ClientDirectory(_ctx.NewDb(), _ctx.Sessions);

    private async Task<(Guid ClientId, Guid Cuid)> AddClientAsync(OrgNode node, string computerName,
        bool requiresApproval = false, string[]? capabilities = null, bool online = false)
    {
        var code = await _ctx.NewEnrollmentCodeService().CreateAsync(node.Id, requiresApproval, cancellationToken: Ct);
        var cuid = Guid.NewGuid();
        var result = await _ctx.NewRegistry().RegisterAsync(new ClientRegistrationRequest(Binding, cuid, code.Code,
            null, new ClientInfo { ComputerName = computerName }, capabilities), Ct);
        if (online)
        {
            await _ctx.NewRegistry().OpenSessionAsync(Binding, cuid, null, Ct);
        }

        return (result.ClientId, cuid);
    }

    private static List<string?> Names(IEnumerable<ClientSnapshot> clients) =>
        clients.Select(c => c.ComputerName).ToList();

    [Fact]
    public async Task GetsSnapshotsWithOnlineState()
    {
        var registered = await AddClientAsync(_class1, "A", capabilities: ["notify"], online: true);
        var directory = NewDirectory();

        var snapshot = (await directory.GetAsync(registered.ClientId, Ct))!;
        Assert.Equal(registered.Cuid, snapshot.Cuid);
        Assert.Equal(_class1.Id, snapshot.OrgNodeId);
        Assert.Equal(Binding, snapshot.BindingId);
        Assert.True(snapshot.IsOnline);
        Assert.Equal(_ctx.Sessions.GetByCuid(registered.Cuid)!.SessionId, snapshot.SessionId);
        Assert.Equal(["notify"], snapshot.Capabilities);
        Assert.Equal("A", snapshot.Info?.ComputerName);
        Assert.Equal(registered.ClientId, (await directory.GetByCuidAsync(registered.Cuid, Ct))?.ClientId);

        _ctx.Sessions.CloseByCuid(registered.Cuid);
        var offline = (await NewDirectory().GetAsync(registered.ClientId, Ct))!;
        Assert.False(offline.IsOnline);
        Assert.Null(offline.SessionId);

        Assert.Null(await directory.GetAsync(Guid.NewGuid(), Ct));
        Assert.Null(await directory.GetByCuidAsync(Guid.NewGuid(), Ct));
    }

    [Fact]
    public async Task ListsClientsBySelector()
    {
        await AddClientAsync(_class1, "C1-A", capabilities: ["notify", "plugin:aglaea.demo@1.2.0"], online: true);
        await AddClientAsync(_class1, "C1-B", requiresApproval: true, capabilities: ["notify"]);
        await AddClientAsync(_class2, "C2-A", capabilities: ["notify"]);
        await AddClientAsync(_otherGrade, "G2-A", online: true);
        var directory = NewDirectory();

        Assert.Equal(["C1-A", "C2-A"], Names(await directory.ListAsync(new ClientSelector([_grade.Id]), Ct)));
        Assert.Empty(await directory.ListAsync(new ClientSelector([_grade.Id], IncludeDescendants: false), Ct));
        Assert.Equal(["C1-A", "C1-B"],
            Names(await directory.ListAsync(new ClientSelector([_class1.Id], ApprovedOnly: false), Ct)));
        Assert.Equal(["C1-A", "C2-A", "G2-A"],
            Names(await directory.ListAsync(new ClientSelector([_grade.Id, _otherGrade.Id, Guid.NewGuid()]), Ct)));
        Assert.Equal(["C1-A", "G2-A"],
            Names(await directory.ListAsync(new ClientSelector([OrgNode.RootId], Online: true), Ct)));
        Assert.Equal(["C2-A"],
            Names(await directory.ListAsync(new ClientSelector([OrgNode.RootId], Online: false), Ct)));
        Assert.Equal(["C1-A"], Names(await directory.ListAsync(
            new ClientSelector([OrgNode.RootId], RequiredCapabilities: ["notify", "plugin:aglaea.demo"]), Ct)));
        Assert.Empty(await directory.ListAsync(new ClientSelector([]), Ct));
    }

    [Fact]
    public async Task ResolvesTargetsAndReportsSkippedClients()
    {
        await AddClientAsync(_class1, "READY", capabilities: ["notify", "screenshot"], online: true);
        await AddClientAsync(_class1, "OFFLINE", capabilities: ["notify", "screenshot"]);
        await AddClientAsync(_class2, "OLD", capabilities: ["notify"], online: true);
        await AddClientAsync(_class2, "PENDING", requiresApproval: true, capabilities: ["notify", "screenshot"]);
        var directory = NewDirectory();

        var result = await directory.ResolveTargetsAsync([_grade.Id], ["notify", "screenshot"], cancellationToken: Ct);

        Assert.Equal(["READY"], Names(result.Targets));
        Assert.Equal(2, result.Skipped.Count);
        var offline = Assert.Single(result.Skipped, s => s.Client.ComputerName == "OFFLINE");
        Assert.Equal(ClientSkipReason.Offline, offline.Reason);
        Assert.Empty(offline.MissingCapabilities);
        var old = Assert.Single(result.Skipped, s => s.Client.ComputerName == "OLD");
        Assert.Equal(ClientSkipReason.MissingCapabilities, old.Reason);
        Assert.Equal(["screenshot"], old.MissingCapabilities);

        var any = await directory.ResolveTargetsAsync([_grade.Id], ["screenshot"], onlineOnly: false, Ct);
        Assert.Equal(["READY", "OFFLINE"], Names(any.Targets));
    }

    [Theory]
    [InlineData("notify", true)]
    [InlineData("restart", false)]
    [InlineData("plugin:aglaea.demo", true)]
    [InlineData("plugin:aglaea.demo@1.2.0", true)]
    [InlineData("plugin:aglaea.demo@1.3.0", false)]
    [InlineData("plugin:aglaea", false)]
    [InlineData("plugin:aglaea.other", false)]
    public void MatchesCapabilities(string required, bool expected)
    {
        string[] capabilities = ["notify", "plugin:aglaea.demo@1.2.0"];

        Assert.Equal(expected, ClientCapabilities.Satisfies(capabilities, required));
    }
}
