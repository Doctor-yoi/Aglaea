using System.Net;
using System.Net.Http.Json;
using Aglaea.Kernel.Access;
using Aglaea.Kernel.Organization;
using Aglaea.Server.Access;
using Aglaea.Server.Auth;
using Aglaea.Server.Organization;
using Aglaea.Server.Tests.Infrastructure;
using Aglaea.Server.Users;
using Aglaea.Testing;
using static Aglaea.Server.Tests.Infrastructure.AuthApi;

namespace Aglaea.Server.Tests;

public sealed class UsersAndRolesApiTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly AglaeaServerFactory _factory = new(postgres);
    private readonly List<HttpClient> _clients = [];
    private HttpClient _root = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        using var client = _factory.CreateClient();
        _root = Track(_factory.CreateClient((await SetupAsync(client)).AccessToken));
    }

    public async ValueTask DisposeAsync()
    {
        _clients.ForEach(c => c.Dispose());
        await _factory.DisposeAsync();
    }

    private HttpClient Track(HttpClient client)
    {
        _clients.Add(client);
        return client;
    }

    private async Task<(Guid Id, HttpClient Client)> UserAsync(string name)
    {
        var (id, client) = await _factory.CreateUserClientAsync(name);
        return (id, Track(client));
    }

    private async Task<OrgNodeDto> NodeAsync(string name)
    {
        var response = await _root.PostAsJsonAsync("/api/v1/org/nodes",
            new CreateOrgNodeRequest(OrgNode.RootId, name, OrgNodeKinds.School), Ct);
        return (await response.Content.ReadFromJsonAsync<OrgNodeDto>(Ct))!;
    }

    [Fact]
    public async Task ReportsCurrentUserAccessAndPermissions()
    {
        var school = await NodeAsync("一中");
        var (teacherId, teacher) = await UserAsync("teacher");
        await _factory.GrantAsync(teacherId, school.Id, KernelPermissions.OrgManage, KernelPermissions.EnrollmentManage);

        var rootAccess = await _root.GetFromJsonAsync<MyAccessDto>("/api/v1/auth/me/access", Ct);
        Assert.True(rootAccess!.IsRoot);

        var teacherAccess = await teacher.GetFromJsonAsync<MyAccessDto>("/api/v1/auth/me/access", Ct);
        Assert.False(teacherAccess!.IsRoot);
        var grant = Assert.Single(teacherAccess.Grants);
        Assert.Equal(school.Id, grant.OrgNodeId);
        Assert.Equal([KernelPermissions.EnrollmentManage, KernelPermissions.OrgManage], grant.Permissions);

        var permissions = await teacher.GetFromJsonAsync<List<PermissionInfo>>("/api/v1/permissions", Ct);
        Assert.Contains(permissions!, p => p.Id == KernelPermissions.UsersManage && p.IsGlobal);
    }

    [Fact]
    public async Task ManagesRolesAndAssignments()
    {
        var school = await NodeAsync("一中");
        var other = await NodeAsync("二中");
        var (teacherId, teacher) = await UserAsync("teacher");

        var created = await _root.PostAsJsonAsync("/api/v1/roles",
            new SaveRoleRequest("学校管理员", "管理一所学校", [KernelPermissions.OrgManage, KernelPermissions.RolesAssign]),
            Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var role = (await created.Content.ReadFromJsonAsync<RoleDto>(Ct))!;

        var roles = await teacher.GetFromJsonAsync<List<RoleDto>>("/api/v1/roles", Ct);
        Assert.Equal(Role.AdministratorId, roles![0].Id);
        await AssertProblemAsync(await _root.PutAsJsonAsync($"/api/v1/roles/{Role.AdministratorId}",
                new SaveRoleRequest("x", null, []), Ct),
            HttpStatusCode.BadRequest, "role_builtin_immutable");
        await AssertProblemAsync(await teacher.PostAsJsonAsync("/api/v1/roles",
                new SaveRoleRequest("x", null, []), Ct),
            HttpStatusCode.Forbidden, "access_denied");

        var assigned = await _root.PostAsJsonAsync("/api/v1/role-assignments",
            new CreateRoleAssignmentRequest(teacherId, role.Id, school.Id), Ct);
        Assert.Equal(HttpStatusCode.Created, assigned.StatusCode);
        var assignment = (await assigned.Content.ReadFromJsonAsync<RoleAssignmentDto>(Ct))!;
        Assert.Equal(("teacher", "学校管理员", "一中"), (assignment.UserName, assignment.RoleName, assignment.OrgNodeName));

        // 被授权者可以在自己的子树中转授角色，但不能授予到子树之外，也不能授予管理员角色。
        var (assistantId, _) = await UserAsync("assistant");
        Assert.Equal(HttpStatusCode.Created, (await teacher.PostAsJsonAsync("/api/v1/role-assignments",
            new CreateRoleAssignmentRequest(assistantId, role.Id, school.Id), Ct)).StatusCode);
        await AssertProblemAsync(await teacher.PostAsJsonAsync("/api/v1/role-assignments",
                new CreateRoleAssignmentRequest(assistantId, role.Id, other.Id), Ct),
            HttpStatusCode.Forbidden, "access_denied");
        await AssertProblemAsync(await teacher.PostAsJsonAsync("/api/v1/role-assignments",
                new CreateRoleAssignmentRequest(assistantId, Role.AdministratorId, school.Id), Ct),
            HttpStatusCode.Forbidden, "access_denied");

        var otherGrant = await _factory.GrantAsync(assistantId, other.Id, KernelPermissions.OrgManage);
        var visible = await teacher.GetFromJsonAsync<List<RoleAssignmentDto>>("/api/v1/role-assignments", Ct);
        Assert.Equal(2, visible!.Count);
        Assert.DoesNotContain(visible, a => a.RoleId == otherGrant);
        Assert.Equal(3, (await _root.GetFromJsonAsync<List<RoleAssignmentDto>>(
            "/api/v1/role-assignments", Ct))!.Count);

        await AssertProblemAsync(await _root.DeleteAsync($"/api/v1/roles/{role.Id}", Ct),
            HttpStatusCode.Conflict, "role_in_use");
        Assert.Equal(HttpStatusCode.NoContent,
            (await _root.DeleteAsync($"/api/v1/role-assignments/{assignment.Id}", Ct)).StatusCode);
        Assert.Empty((await teacher.GetFromJsonAsync<MyAccessDto>("/api/v1/auth/me/access", Ct))!.Grants);
    }

    [Fact]
    public async Task UserManagersManageOnlyLesserUsers()
    {
        var (managerId, manager) = await UserAsync("manager");
        await _factory.GrantAsync(managerId, OrgNode.RootId,
            KernelPermissions.UsersManage, KernelPermissions.RolesAssign, KernelPermissions.OrgManage);
        var (peerId, _) = await UserAsync("peer");
        await _factory.GrantAsync(peerId, OrgNode.RootId, KernelPermissions.UsersManage, KernelPermissions.PluginsManage);
        var (teacherId, teacher) = await UserAsync("teacher");
        await _factory.GrantAsync(teacherId, OrgNode.RootId, KernelPermissions.OrgManage);
        var rootId = (await _root.GetFromJsonAsync<CurrentUser>("/api/v1/auth/me", Ct))!.Id;

        var created = await manager.PostAsJsonAsync("/api/v1/users",
            new CreateUserRequest("new-user", "new-user-pass-1", "新用户"), Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("新用户", (await created.Content.ReadFromJsonAsync<UserDto>(Ct))!.DisplayName);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync("/api/v1/users",
            new CreateUserRequest("weak", "short"), Ct)).StatusCode);
        // root、manager、peer、teacher、new-user
        Assert.Equal(5, (await manager.GetFromJsonAsync<List<UserDto>>("/api/v1/users", Ct))!.Count);
        await AssertProblemAsync(await teacher.GetAsync("/api/v1/users", Ct), HttpStatusCode.Forbidden, "access_denied");

        Assert.Equal(HttpStatusCode.NoContent,
            (await manager.PostAsync($"/api/v1/users/{teacherId}/disable", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await teacher.GetAsync("/api/v1/auth/me", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await manager.PostAsync($"/api/v1/users/{teacherId}/enable", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsJsonAsync($"/api/v1/users/{teacherId}/reset-password",
            new ResetPasswordRequest("reset-pass-1"), Ct)).StatusCode);
        using var anonymous = _factory.CreateClient();
        var renewed = await ReadTokensAsync(await LoginAsync(anonymous, "teacher", "reset-pass-1"));
        var teacherAgain = Track(_factory.CreateClient(renewed.AccessToken));

        await AssertProblemAsync(await manager.PostAsync($"/api/v1/users/{peerId}/disable", null, Ct),
            HttpStatusCode.Forbidden, "access_denied");
        await AssertProblemAsync(await manager.PostAsync($"/api/v1/users/{rootId}/disable", null, Ct),
            HttpStatusCode.Forbidden, "user_root_immutable");
        await AssertProblemAsync(await manager.PostAsync($"/api/v1/users/{managerId}/disable", null, Ct),
            HttpStatusCode.BadRequest, "user_self_management");
        await AssertProblemAsync(await teacherAgain.PostAsync($"/api/v1/users/{managerId}/disable", null, Ct),
            HttpStatusCode.Forbidden, "access_denied");
    }

    [Fact]
    public async Task DisabledHigherPrivilegedUsersStayOutOfReach()
    {
        var (managerId, manager) = await UserAsync("manager");
        await _factory.GrantAsync(managerId, OrgNode.RootId, KernelPermissions.UsersManage, KernelPermissions.RolesAssign);
        var (adminId, _) = await UserAsync("admin");
        Assert.Equal(HttpStatusCode.Created, (await _root.PostAsJsonAsync("/api/v1/role-assignments",
            new CreateRoleAssignmentRequest(adminId, Role.AdministratorId, OrgNode.RootId), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await _root.PostAsync($"/api/v1/users/{adminId}/disable", null, Ct)).StatusCode);

        await AssertProblemAsync(await manager.PostAsync($"/api/v1/users/{adminId}/enable", null, Ct),
            HttpStatusCode.Forbidden, "access_denied");
        await AssertProblemAsync(await manager.PostAsJsonAsync($"/api/v1/users/{adminId}/reset-password",
                new ResetPasswordRequest("taken-over-1"), Ct),
            HttpStatusCode.Forbidden, "access_denied");
    }

    [Fact]
    public async Task UnlocksResetsTwoFactorAndDeletesUsers()
    {
        var (teacherId, _) = await UserAsync("teacher");
        using var anonymous = _factory.CreateClient();
        for (var i = 0; i < 5; i++)
        {
            await LoginAsync(anonymous, "teacher", "wrong-password");
        }

        var locked = await _root.GetFromJsonAsync<List<UserDto>>("/api/v1/users", Ct);
        Assert.True(locked!.Single(u => u.Id == teacherId).IsLockedOut);
        Assert.Equal(HttpStatusCode.NoContent,
            (await _root.PostAsync($"/api/v1/users/{teacherId}/unlock", null, Ct)).StatusCode);
        await ReadTokensAsync(await LoginAsync(anonymous, "teacher", "user-password-1"));

        Assert.Equal(HttpStatusCode.NoContent,
            (await _root.PostAsync($"/api/v1/users/{teacherId}/reset-2fa", null, Ct)).StatusCode);

        await _factory.GrantAsync(teacherId, OrgNode.RootId, KernelPermissions.OrgManage);
        Assert.Equal(HttpStatusCode.NoContent, (await _root.DeleteAsync($"/api/v1/users/{teacherId}", Ct)).StatusCode);
        Assert.Empty((await _root.GetFromJsonAsync<List<RoleAssignmentDto>>("/api/v1/role-assignments", Ct))!);
        await AssertProblemAsync(await _root.DeleteAsync($"/api/v1/users/{teacherId}", Ct),
            HttpStatusCode.NotFound, "user_not_found");
    }
}
