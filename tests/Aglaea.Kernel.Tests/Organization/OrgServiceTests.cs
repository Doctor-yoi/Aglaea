using Aglaea.PluginSdk;
using Aglaea.Kernel.Data;
using Aglaea.Kernel.Organization;
using Aglaea.Testing;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Kernel.Tests.Organization;

public sealed class OrgServiceTests(PostgresFixture postgres) : IAsyncLifetime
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

    private OrgService NewService()
    {
        var db = _createDb();
        _contexts.Add(db);
        return new OrgService(db, _time);
    }

    [Fact]
    public async Task RootNodeIsCreatedByMigration()
    {
        var root = await NewService().GetAsync(OrgNode.RootId, Ct);

        Assert.Null(root.ParentId);
        Assert.Equal(OrgNodeKinds.Root, root.Kind);
        Assert.Equal(0, root.Depth);
    }

    [Fact]
    public async Task CreatesHierarchyAndQueriesSubtrees()
    {
        var service = NewService();
        var school = await service.CreateAsync(OrgNode.RootId, " 第一中学 ", OrgNodeKinds.School, cancellationToken: Ct);
        var grade = await service.CreateAsync(school.Id, "高一", OrgNodeKinds.Grade, cancellationToken: Ct);
        var class1 = await service.CreateAsync(grade.Id, "1班", OrgNodeKinds.Class, cancellationToken: Ct);
        var other = await service.CreateAsync(OrgNode.RootId, "第二中学", OrgNodeKinds.School, cancellationToken: Ct);

        Assert.Equal("第一中学", school.Name);
        Assert.Equal(3, class1.Depth);
        Assert.Equal(_time.Now, class1.CreatedAt);
        Assert.Equal([school.Id, grade.Id, class1.Id],
            (await service.GetSubtreeIdsAsync(school.Id, Ct)).Order());
        Assert.Equal(5, (await service.GetAllAsync(Ct)).Count);
        Assert.True(await service.IsInSubtreeAsync(school.Id, class1.Id, Ct));
        Assert.True(await service.IsInSubtreeAsync(class1.Id, class1.Id, Ct));
        Assert.True(await service.IsInSubtreeAsync(OrgNode.RootId, other.Id, Ct));
        Assert.False(await service.IsInSubtreeAsync(other.Id, class1.Id, Ct));
        Assert.False(await service.IsInSubtreeAsync(class1.Id, school.Id, Ct));
    }

    [Fact]
    public async Task RejectsInvalidAndDuplicateNodes()
    {
        var service = NewService();
        var school = await service.CreateAsync(OrgNode.RootId, "第一中学", OrgNodeKinds.School, cancellationToken: Ct);
        var other = await service.CreateAsync(OrgNode.RootId, "第二中学", OrgNodeKinds.School, cancellationToken: Ct);
        await service.CreateAsync(school.Id, "高一", OrgNodeKinds.Grade, cancellationToken: Ct);

        await AssertDomainErrorAsync("org_node_name_conflict",
            () => service.CreateAsync(school.Id, "高一", OrgNodeKinds.Grade, cancellationToken: Ct));
        await service.CreateAsync(other.Id, "高一", OrgNodeKinds.Grade, cancellationToken: Ct);
        await AssertDomainErrorAsync("org_node_name_invalid",
            () => service.CreateAsync(school.Id, "   ", OrgNodeKinds.Grade, cancellationToken: Ct));
        await AssertDomainErrorAsync("org_node_name_invalid",
            () => service.CreateAsync(school.Id, new string('a', 65), OrgNodeKinds.Grade, cancellationToken: Ct));
        await AssertDomainErrorAsync("org_node_kind_invalid",
            () => service.CreateAsync(school.Id, "x", OrgNodeKinds.Root, cancellationToken: Ct));
        await AssertDomainErrorAsync("org_node_kind_invalid",
            () => service.CreateAsync(school.Id, "x", "Bad Kind", cancellationToken: Ct));
        await AssertDomainErrorAsync("org_node_not_found",
            () => service.CreateAsync(Guid.NewGuid(), "x", OrgNodeKinds.Group, cancellationToken: Ct));
    }

    [Fact]
    public async Task UpdatesNodesButKeepsRootKind()
    {
        var service = NewService();
        var a = await service.CreateAsync(OrgNode.RootId, "A", OrgNodeKinds.School, cancellationToken: Ct);
        await service.CreateAsync(OrgNode.RootId, "B", OrgNodeKinds.School, cancellationToken: Ct);

        var updated = await service.UpdateAsync(a.Id, "A2", "campus", 5, Ct);
        Assert.Equal(("A2", "campus", 5), (updated.Name, updated.Kind, updated.SortOrder));
        await AssertDomainErrorAsync("org_node_name_conflict", () => service.UpdateAsync(a.Id, "B", "campus", 0, Ct));

        var root = await service.UpdateAsync(OrgNode.RootId, "示例教育局", OrgNodeKinds.Root, 0, Ct);
        Assert.Equal("示例教育局", root.Name);
        await AssertDomainErrorAsync("org_root_kind_immutable",
            () => service.UpdateAsync(OrgNode.RootId, "x", OrgNodeKinds.School, 0, Ct));
    }

    [Fact]
    public async Task MovesSubtreeAndRewritesDescendantPaths()
    {
        var service = NewService();
        var school1 = await service.CreateAsync(OrgNode.RootId, "一中", OrgNodeKinds.School, cancellationToken: Ct);
        var school2 = await service.CreateAsync(OrgNode.RootId, "二中", OrgNodeKinds.School, cancellationToken: Ct);
        var grade = await service.CreateAsync(school1.Id, "高一", OrgNodeKinds.Grade, cancellationToken: Ct);
        var class1 = await service.CreateAsync(grade.Id, "1班", OrgNodeKinds.Class, cancellationToken: Ct);

        var moved = await service.MoveAsync(grade.Id, school2.Id, Ct);

        Assert.Equal(school2.Id, moved.ParentId);
        var fresh = NewService();
        Assert.True(await fresh.IsInSubtreeAsync(school2.Id, class1.Id, Ct));
        Assert.False(await fresh.IsInSubtreeAsync(school1.Id, class1.Id, Ct));
        var movedClass = await fresh.GetAsync(class1.Id, Ct);
        Assert.Equal((await fresh.GetAsync(grade.Id, Ct)).Path + class1.Id.ToString("N") + "/", movedClass.Path);
        Assert.Equal(3, movedClass.Depth);
    }

    [Fact]
    public async Task RejectsInvalidMoves()
    {
        var service = NewService();
        var school = await service.CreateAsync(OrgNode.RootId, "一中", OrgNodeKinds.School, cancellationToken: Ct);
        var grade = await service.CreateAsync(school.Id, "高一", OrgNodeKinds.Grade, cancellationToken: Ct);
        var other = await service.CreateAsync(OrgNode.RootId, "二中", OrgNodeKinds.School, cancellationToken: Ct);
        await service.CreateAsync(other.Id, "高一", OrgNodeKinds.Grade, cancellationToken: Ct);

        await AssertDomainErrorAsync("org_root_immovable", () => service.MoveAsync(OrgNode.RootId, school.Id, Ct));
        await AssertDomainErrorAsync("org_move_into_descendant", () => service.MoveAsync(school.Id, grade.Id, Ct));
        await AssertDomainErrorAsync("org_move_into_descendant", () => service.MoveAsync(school.Id, school.Id, Ct));
        await AssertDomainErrorAsync("org_node_name_conflict", () => service.MoveAsync(grade.Id, other.Id, Ct));
        await AssertDomainErrorAsync("org_node_not_found", () => service.MoveAsync(grade.Id, Guid.NewGuid(), Ct));
    }

    [Fact]
    public async Task DeletesOnlyLeafNodesAndCascadesEnrollmentCodes()
    {
        var service = NewService();
        var school = await service.CreateAsync(OrgNode.RootId, "一中", OrgNodeKinds.School, cancellationToken: Ct);
        var grade = await service.CreateAsync(school.Id, "高一", OrgNodeKinds.Grade, cancellationToken: Ct);
        var db = _createDb();
        _contexts.Add(db);
        await new EnrollmentCodeService(db, _time).CreateAsync(grade.Id, false, cancellationToken: Ct);

        await AssertDomainErrorAsync("org_root_undeletable", () => service.DeleteAsync(OrgNode.RootId, Ct));
        await AssertDomainErrorAsync("org_node_has_children", () => service.DeleteAsync(school.Id, Ct));

        await service.DeleteAsync(grade.Id, Ct);
        await service.DeleteAsync(school.Id, Ct);

        Assert.Single(await NewService().GetAllAsync(Ct));
        Assert.False(await db.EnrollmentCodes.AnyAsync(Ct));
        await AssertDomainErrorAsync("org_node_not_found", () => service.DeleteAsync(grade.Id, Ct));
    }

    [Fact]
    public async Task ConcurrentStructureChangesKeepPathsConsistent()
    {
        var school = await NewService().CreateAsync(OrgNode.RootId, "一中", OrgNodeKinds.School, cancellationToken: Ct);
        var target = await NewService().CreateAsync(OrgNode.RootId, "二中", OrgNodeKinds.School, cancellationToken: Ct);
        var grade = await NewService().CreateAsync(school.Id, "高一", OrgNodeKinds.Grade, cancellationToken: Ct);

        // 在移动年级的同时向其中添加班级，所有班级的路径都必须跟随年级的最终位置。
        var services = Enumerable.Range(0, 10).Select(_ => NewService()).ToList();
        var mover = NewService();
        var creates = services.Select((s, i) =>
            s.CreateAsync(grade.Id, $"{i + 1}班", OrgNodeKinds.Class, cancellationToken: Ct));
        await Task.WhenAll(creates.Append(mover.MoveAsync(grade.Id, target.Id, Ct)));

        var check = NewService();
        var gradePath = (await check.GetAsync(grade.Id, Ct)).Path;
        var classes = (await check.GetAllAsync(Ct)).Where(n => n.ParentId == grade.Id).ToList();
        Assert.Equal(10, classes.Count);
        Assert.All(classes, c => Assert.Equal(gradePath + c.Id.ToString("N") + "/", c.Path));
        Assert.True(await check.IsInSubtreeAsync(target.Id, grade.Id, Ct));
    }

    private static async Task AssertDomainErrorAsync(string code, Func<Task> action)
    {
        var exception = await Assert.ThrowsAnyAsync<DomainException>(action);
        Assert.Equal(code, exception.Code);
    }
}
