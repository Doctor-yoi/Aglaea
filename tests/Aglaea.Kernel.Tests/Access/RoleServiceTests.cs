using Aglaea.Kernel.Access;
using Aglaea.Kernel.Data;
using Aglaea.Kernel.Identity;
using Aglaea.Kernel.Organization;
using Aglaea.PluginSdk;
using Aglaea.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aglaea.Kernel.Tests.Access;

public sealed class RoleServiceTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly TestTimeProvider _time = new();
    private readonly List<AglaeaDbContext> _contexts = [];
    private readonly PermissionRegistry _registry = new(
    [
        KernelPermissions.Source,
        new PermissionSource("aglaea.test", [new("test.read", "查看", "", false, "aglaea.test")]),
    ], NullLogger<PermissionRegistry>.Instance);

    private Func<AglaeaDbContext> _createDb = null!;
    private OrgNode _school = null!;
    private OrgNode _grade = null!;
    private OrgNode _otherSchool = null!;
    private Guid _rootUser;
    private Guid _schoolAdmin;
    private Guid _teacher;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _createDb = await postgres.CreateKernelDatabaseAsync();
        var org = new OrgService(NewDb(), _time);
        _school = await org.CreateAsync(OrgNode.RootId, "一中", OrgNodeKinds.School, cancellationToken: Ct);
        _grade = await org.CreateAsync(_school.Id, "高一", OrgNodeKinds.Grade, cancellationToken: Ct);
        _otherSchool = await org.CreateAsync(OrgNode.RootId, "二中", OrgNodeKinds.School, cancellationToken: Ct);

        var db = NewDb();
        _rootUser = AddUser(db, "root", isRoot: true);
        _schoolAdmin = AddUser(db, "school-admin");
        _teacher = AddUser(db, "teacher");
        await db.SaveChangesAsync(Ct);
    }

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

    private RoleService NewService()
    {
        var db = NewDb();
        return new RoleService(db, _registry, new AccessService(db), _time);
    }

    private Task<UserAccess> AccessOf(Guid userId) => new AccessService(NewDb()).GetAccessAsync(userId, cancellationToken: Ct);

    private static Guid AddUser(AglaeaDbContext db, string name, bool isRoot = false)
    {
        var user = new AglaeaUser
        {
            Id = Guid.CreateVersion7(),
            UserName = name,
            NormalizedUserName = name.ToUpperInvariant(),
            SecurityStamp = Guid.NewGuid().ToString(),
            IsRoot = isRoot,
        };
        db.Users.Add(user);
        return user.Id;
    }

    /// <summary>
    /// 由 root 在一中授予学校管理员一个可以管理组织架构、授予角色的角色。
    /// </summary>
    private async Task<Role> SetupSchoolAdminAsync()
    {
        var root = await AccessOf(_rootUser);
        var role = await NewService().CreateRoleAsync(root, "学校管理员", null,
            [KernelPermissions.OrgManage, KernelPermissions.RolesAssign, KernelPermissions.OrgManage], Ct);
        await NewService().AssignAsync(root, _schoolAdmin, role.Id, _school.Id, Ct);
        return role;
    }

    [Fact]
    public async Task AdministratorRoleIsSeededAndImmutable()
    {
        var root = await AccessOf(_rootUser);
        var admin = await NewService().GetRoleAsync(Role.AdministratorId, Ct);

        Assert.True(admin.IsBuiltin);
        Assert.Equal([KernelPermissions.All], admin.Permissions);
        await AssertErrorAsync("role_builtin_immutable",
            () => NewService().UpdateRoleAsync(root, Role.AdministratorId, "x", null, [], Ct));
        await AssertErrorAsync("role_builtin_immutable",
            () => NewService().DeleteRoleAsync(root, Role.AdministratorId, Ct));
    }

    [Fact]
    public async Task ValidatesRoleDefinitions()
    {
        var root = await AccessOf(_rootUser);
        var role = await NewService().CreateRoleAsync(root, " 班主任 ", " 管理本班 ",
            ["test.read", KernelPermissions.EnrollmentManage, "test.read"], Ct);

        Assert.Equal("班主任", role.Name);
        Assert.Equal("管理本班", role.Description);
        Assert.Equal([KernelPermissions.EnrollmentManage, "test.read"], role.Permissions);
        await AssertErrorAsync("role_name_conflict", () => NewService().CreateRoleAsync(root, "班主任", null, [], Ct));
        await AssertErrorAsync("role_permission_unknown",
            () => NewService().CreateRoleAsync(root, "x", null, ["missing.permission"], Ct));
        await AssertErrorAsync("role_permission_unknown",
            () => NewService().CreateRoleAsync(root, "x", null, [KernelPermissions.All], Ct));
        await AssertErrorAsync("role_name_invalid", () => NewService().CreateRoleAsync(root, " ", null, [], Ct));
    }

    [Fact]
    public async Task RoleManagersCannotEscalateThroughRoleDefinitions()
    {
        var root = await AccessOf(_rootUser);
        var managerRole = await NewService().CreateRoleAsync(root, "角色管理员", null,
            [KernelPermissions.RolesManage, KernelPermissions.OrgManage], Ct);
        await NewService().AssignAsync(root, _teacher, managerRole.Id, OrgNode.RootId, Ct);
        var strong = await NewService().CreateRoleAsync(root, "强角色", null,
            [KernelPermissions.UsersManage], Ct);
        var manager = await AccessOf(_teacher);

        var weak = await NewService().CreateRoleAsync(manager, "弱角色", null, [KernelPermissions.OrgManage], Ct);
        await AssertErrorAsync("access_denied", () => NewService().CreateRoleAsync(manager, "x", null,
            [KernelPermissions.UsersManage], Ct));
        await AssertErrorAsync("access_denied", () => NewService().UpdateRoleAsync(manager, weak.Id, "弱角色", null,
            [KernelPermissions.OrgManage, KernelPermissions.UsersManage], Ct));
        await AssertErrorAsync("access_denied", () => NewService().UpdateRoleAsync(manager, strong.Id, "强角色", null,
            [], Ct));
        await AssertErrorAsync("access_denied", () => NewService().DeleteRoleAsync(manager, strong.Id, Ct));

        // 没有管理角色权限的用户什么都不能做。
        var schoolAdmin = await AccessOf(_schoolAdmin);
        await AssertErrorAsync("access_denied", () => NewService().CreateRoleAsync(schoolAdmin, "y", null, [], Ct));
    }

    [Fact]
    public async Task DelegatedAdminsCanGrantOnlyWithinScopeAndPrivileges()
    {
        await SetupSchoolAdminAsync();
        var root = await AccessOf(_rootUser);
        var orgOnly = await NewService().CreateRoleAsync(root, "组织维护", null, [KernelPermissions.OrgManage], Ct);
        var enrollment = await NewService().CreateRoleAsync(root, "注册码", null,
            [KernelPermissions.EnrollmentManage], Ct);
        var schoolAdmin = await AccessOf(_schoolAdmin);

        var assignment = await NewService().AssignAsync(schoolAdmin, _teacher, orgOnly.Id, _grade.Id, Ct);
        Assert.Equal(_schoolAdmin, assignment.CreatedByUserId);
        var teacher = await AccessOf(_teacher);
        Assert.True(teacher.Has(KernelPermissions.OrgManage, _grade.Path));
        Assert.False(teacher.Has(KernelPermissions.OrgManage, _school.Path));

        await AssertErrorAsync("access_denied",
            () => NewService().AssignAsync(schoolAdmin, _teacher, orgOnly.Id, _otherSchool.Id, Ct));
        await AssertErrorAsync("access_denied",
            () => NewService().AssignAsync(schoolAdmin, _teacher, enrollment.Id, _grade.Id, Ct));
        await AssertErrorAsync("access_denied",
            () => NewService().AssignAsync(schoolAdmin, _teacher, Role.AdministratorId, _grade.Id, Ct));
        await AssertErrorAsync("role_assignment_exists",
            () => NewService().AssignAsync(schoolAdmin, _teacher, orgOnly.Id, _grade.Id, Ct));
        await AssertErrorAsync("user_root_immutable",
            () => NewService().AssignAsync(root, _rootUser, orgOnly.Id, _grade.Id, Ct));

        // 学校管理员不能撤销根节点上由 root 授予的授权，但可以撤销自己子树中的授权。
        var rootGrant = await NewService().AssignAsync(root, _teacher, enrollment.Id, OrgNode.RootId, Ct);
        await AssertErrorAsync("access_denied", () => NewService().RevokeAsync(schoolAdmin, rootGrant.Id, Ct));
        await NewService().RevokeAsync(schoolAdmin, assignment.Id, Ct);
        Assert.False((await AccessOf(_teacher)).Has(KernelPermissions.OrgManage, _grade.Path));
    }

    [Fact]
    public async Task ReferencedRolesAndNodesCannotBeDeleted()
    {
        var role = await SetupSchoolAdminAsync();
        var root = await AccessOf(_rootUser);

        await AssertErrorAsync("role_in_use", () => NewService().DeleteRoleAsync(root, role.Id, Ct));
        await new OrgService(NewDb(), _time).DeleteAsync(_grade.Id, Ct);
        await AssertErrorAsync("org_node_in_use", () => new OrgService(NewDb(), _time).DeleteAsync(_school.Id, Ct));

        var assignment = Assert.Single(await NewService().ListAssignmentsAsync(userId: _schoolAdmin, cancellationToken: Ct));
        Assert.Equal("学校管理员", assignment.Role.Name);
        Assert.Equal("一中", assignment.OrgNode.Name);
        await NewService().RevokeAsync(root, assignment.Id, Ct);
        await NewService().DeleteRoleAsync(root, role.Id, Ct);
    }

    [Fact]
    public async Task DisabledUsersHaveNoAccess()
    {
        await SetupSchoolAdminAsync();
        Assert.NotEmpty((await AccessOf(_schoolAdmin)).Grants);

        var db = NewDb();
        var user = await db.Users.FindAsync([_schoolAdmin], Ct);
        user!.IsDisabled = true;
        await db.SaveChangesAsync(Ct);

        Assert.Same(UserAccess.None, await AccessOf(_schoolAdmin));
        Assert.NotEmpty((await new AccessService(NewDb()).GetAccessAsync(_schoolAdmin, includeDisabled: true, Ct)).Grants);
        Assert.Same(UserAccess.None, await AccessOf(Guid.NewGuid()));
    }

    private static async Task AssertErrorAsync(string code, Func<Task> action)
    {
        var exception = await Assert.ThrowsAnyAsync<DomainException>(action);
        Assert.Equal(code, exception.Code);
    }
}
