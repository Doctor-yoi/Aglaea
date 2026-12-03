using Aglaea.Kernel.Access;

namespace Aglaea.Kernel.Tests.Access;

public class UserAccessTests
{
    private const string Root = "/r/";
    private const string School = "/r/s/";
    private const string Grade = "/r/s/g/";
    private const string Other = "/r/o/";

    private static AccessGrant Grant(string path, params string[] permissions) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), path, permissions.ToHashSet());

    [Fact]
    public void GrantsApplyToWholeSubtreeOnly()
    {
        var access = new UserAccess(Guid.NewGuid(), false, [Grant(School, "org.manage")]);

        Assert.True(access.Has("org.manage", School));
        Assert.True(access.Has("org.manage", Grade));
        Assert.False(access.Has("org.manage", Root));
        Assert.False(access.Has("org.manage", Other));
        Assert.False(access.Has("enrollment.manage", Grade));
        Assert.True(access.CanSee(Grade));
        Assert.False(access.CanSee(Other));
    }

    [Fact]
    public void PermissionsFromDifferentGrantsCombine()
    {
        var access = new UserAccess(Guid.NewGuid(), false,
            [Grant(School, "org.manage"), Grant(Grade, "enrollment.manage")]);

        Assert.True(access.HasAll(["org.manage", "enrollment.manage"], Grade));
        Assert.False(access.HasAll(["org.manage", "enrollment.manage"], School));
    }

    [Fact]
    public void WildcardCoversEverythingButOnlyWildcardSatisfiesWildcard()
    {
        var admin = new UserAccess(Guid.NewGuid(), false, [Grant(School, KernelPermissions.All)]);
        var everything = new UserAccess(Guid.NewGuid(), false,
            [Grant(School, "org.manage", "enrollment.manage", "roles.assign")]);

        Assert.True(admin.Has("plugin.anything", Grade));
        Assert.True(admin.HasAll([KernelPermissions.All], Grade));
        Assert.False(everything.HasAll([KernelPermissions.All], Grade));
        Assert.False(everything.CanGrant([KernelPermissions.All], Grade));
    }

    [Fact]
    public void RootHasEverything()
    {
        var root = new UserAccess(Guid.NewGuid(), true, []);

        Assert.True(root.Has("anything", Root));
        Assert.True(root.HasAll([KernelPermissions.All], Root));
        Assert.Null(root.PermittedSubtrees("anything"));
    }

    [Fact]
    public void PermittedSubtreesDropNestedGrants()
    {
        var access = new UserAccess(Guid.NewGuid(), false,
        [
            Grant(Grade, "org.manage"), Grant(School, "org.manage"), Grant(Other, "enrollment.manage"),
            Grant(School, KernelPermissions.All),
        ]);

        Assert.Equal([School], access.PermittedSubtrees("org.manage")!.Select(s => s.NodePath));
        Assert.Equal([Other, School], access.PermittedSubtrees("enrollment.manage")!.Select(s => s.NodePath).Order());
    }

    [Fact]
    public void CanGrantRequiresAssignPermissionAndAllRolePermissions()
    {
        var access = new UserAccess(Guid.NewGuid(), false, [Grant(School, "roles.assign", "org.manage")]);

        Assert.True(access.CanGrant(["org.manage"], Grade));
        Assert.False(access.CanGrant(["org.manage", "enrollment.manage"], Grade));
        Assert.False(access.CanGrant(["org.manage"], Other));

        var noAssign = new UserAccess(Guid.NewGuid(), false, [Grant(School, "org.manage")]);
        Assert.False(noAssign.CanGrant(["org.manage"], Grade));
    }

    [Fact]
    public void CanManageOnlyUsersWithLesserAccess()
    {
        var manager = new UserAccess(Guid.NewGuid(), false,
            [Grant(Root, "users.manage", "roles.assign", "org.manage")]);
        var teacher = new UserAccess(Guid.NewGuid(), false, [Grant(Grade, "org.manage")]);
        var peer = new UserAccess(Guid.NewGuid(), false, [Grant(Root, "users.manage", "enrollment.manage")]);
        var root = new UserAccess(Guid.NewGuid(), true, []);
        var nobody = new UserAccess(Guid.NewGuid(), false, []);

        Assert.True(manager.CanManage(teacher, Root));
        Assert.True(manager.CanManage(nobody, Root));
        Assert.False(manager.CanManage(peer, Root));
        Assert.False(manager.CanManage(root, Root));
        Assert.False(root.CanManage(root, Root));
        Assert.True(root.CanManage(peer, Root));
        Assert.False(teacher.CanManage(nobody, Root));
    }
}
