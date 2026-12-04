using Aglaea.Kernel.Data;
using Aglaea.Kernel.Organization;
using Aglaea.Testing;

namespace Aglaea.Kernel.Tests.Organization;

public sealed class OrgDirectoryTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly TestTimeProvider _time = new();
    private readonly List<AglaeaDbContext> _contexts = [];
    private Func<AglaeaDbContext> _createDb = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _createDb = await postgres.CreateKernelDatabaseAsync();

    public async ValueTask DisposeAsync()
    {
        foreach (var db in _contexts)
        {
            await db.DisposeAsync();
        }
    }

    private AglaeaDbContext NewDb()
    {
        var db = _createDb();
        _contexts.Add(db);
        return db;
    }

    [Fact]
    public async Task ReturnsNodesPathsAndSubtrees()
    {
        var org = new OrgService(NewDb(), _time);
        var grade = await org.CreateAsync(OrgNode.RootId, "高一", OrgNodeKinds.Grade, cancellationToken: Ct);
        var class1 = await org.CreateAsync(grade.Id, "1班", OrgNodeKinds.Class, cancellationToken: Ct);
        var class2 = await org.CreateAsync(grade.Id, "2班", OrgNodeKinds.Class, cancellationToken: Ct);
        var other = await org.CreateAsync(OrgNode.RootId, "高二", OrgNodeKinds.Grade, cancellationToken: Ct);
        var directory = new OrgDirectory(NewDb());

        var snapshot = (await directory.GetAsync(class1.Id, Ct))!;
        Assert.Equal("1班", snapshot.Name);
        Assert.Equal(OrgNodeKinds.Class, snapshot.Kind);
        Assert.Equal(grade.Id, snapshot.ParentId);
        Assert.Equal([OrgNode.RootId, grade.Id], snapshot.AncestorIds);
        Assert.Empty((await directory.GetAsync(OrgNode.RootId, Ct))!.AncestorIds);
        Assert.Null(await directory.GetAsync(Guid.NewGuid(), Ct));

        Assert.Equal([OrgNode.RootId, grade.Id, class1.Id],
            (await directory.GetPathAsync(class1.Id, Ct)).Select(n => n.Id));
        Assert.Empty(await directory.GetPathAsync(Guid.NewGuid(), Ct));

        Assert.Equal(new[] { grade.Id, class1.Id, class2.Id }.Order(),
            (await directory.GetSubtreeIdsAsync(grade.Id, Ct)).Order());
        Assert.Equal(5, (await directory.GetSubtreeIdsAsync(OrgNode.RootId, Ct)).Count);
        Assert.Equal([other.Id], await directory.GetSubtreeIdsAsync(other.Id, Ct));
        Assert.Empty(await directory.GetSubtreeIdsAsync(Guid.NewGuid(), Ct));
    }
}
