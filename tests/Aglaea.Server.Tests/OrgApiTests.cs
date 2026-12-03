using System.Net;
using System.Net.Http.Json;
using Aglaea.Kernel.Access;
using Aglaea.Kernel.Organization;
using Aglaea.Server.Organization;
using Aglaea.Server.Tests.Infrastructure;
using Aglaea.Testing;
using static Aglaea.Server.Tests.Infrastructure.AuthApi;

namespace Aglaea.Server.Tests;

public sealed class OrgApiTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly AglaeaServerFactory _factory = new(postgres);
    private HttpClient _root = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        using var client = _factory.CreateClient();
        _root = _factory.CreateClient((await SetupAsync(client)).AccessToken);
    }

    public async ValueTask DisposeAsync()
    {
        _root.Dispose();
        await _factory.DisposeAsync();
    }

    private static async Task<OrgNodeDto> CreateNodeAsync(HttpClient client, Guid parentId, string name,
        string kind = OrgNodeKinds.Group)
    {
        var response = await client.PostAsJsonAsync("/api/v1/org/nodes",
            new CreateOrgNodeRequest(parentId, name, kind), Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrgNodeDto>(Ct))!;
    }

    private static async Task<List<OrgNodeDto>> ListAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<List<OrgNodeDto>>("/api/v1/org/nodes", Ct))!;

    [Fact]
    public async Task RootManagesTheWholeTree()
    {
        var school = await CreateNodeAsync(_root, OrgNode.RootId, "一中", OrgNodeKinds.School);
        var other = await CreateNodeAsync(_root, OrgNode.RootId, "二中", OrgNodeKinds.School);
        var grade = await CreateNodeAsync(_root, school.Id, "高一", OrgNodeKinds.Grade);

        var nodes = await ListAsync(_root);
        Assert.Equal(4, nodes.Count);
        Assert.All(nodes, n => Assert.True(n.Accessible));

        var renamed = await _root.PutAsJsonAsync($"/api/v1/org/nodes/{grade.Id}",
            new UpdateOrgNodeRequest("高一年级", OrgNodeKinds.Grade, 1), Ct);
        Assert.Equal("高一年级", (await renamed.Content.ReadFromJsonAsync<OrgNodeDto>(Ct))!.Name);

        var moved = await _root.PostAsJsonAsync($"/api/v1/org/nodes/{grade.Id}/move",
            new MoveOrgNodeRequest(other.Id), Ct);
        Assert.Equal(other.Id, (await moved.Content.ReadFromJsonAsync<OrgNodeDto>(Ct))!.ParentId);

        await AssertProblemAsync(await _root.PostAsJsonAsync("/api/v1/org/nodes",
                new CreateOrgNodeRequest(other.Id, "高一年级", OrgNodeKinds.Grade), Ct),
            HttpStatusCode.Conflict, "org_node_name_conflict");
        await AssertProblemAsync(await _root.DeleteAsync($"/api/v1/org/nodes/{other.Id}", Ct),
            HttpStatusCode.Conflict, "org_node_has_children");
        await AssertProblemAsync(await _root.DeleteAsync($"/api/v1/org/nodes/{OrgNode.RootId}", Ct),
            HttpStatusCode.BadRequest, "org_root_undeletable");
        await AssertProblemAsync(await _root.DeleteAsync($"/api/v1/org/nodes/{Guid.NewGuid()}", Ct),
            HttpStatusCode.NotFound, "org_node_not_found");

        Assert.Equal(HttpStatusCode.NoContent, (await _root.DeleteAsync($"/api/v1/org/nodes/{grade.Id}", Ct)).StatusCode);
        Assert.Equal(3, (await ListAsync(_root)).Count);
    }

    [Fact]
    public async Task DelegatedAdminsWorkOnlyWithinTheirSubtree()
    {
        var school = await CreateNodeAsync(_root, OrgNode.RootId, "一中", OrgNodeKinds.School);
        var other = await CreateNodeAsync(_root, OrgNode.RootId, "二中", OrgNodeKinds.School);
        var (adminId, admin) = await _factory.CreateUserClientAsync("school-admin");
        await _factory.GrantAsync(adminId, school.Id, KernelPermissions.OrgManage);

        var nodes = await ListAsync(admin);
        Assert.Equal(new HashSet<Guid> { OrgNode.RootId, school.Id }, nodes.Select(n => n.Id).ToHashSet());
        Assert.False(nodes.Single(n => n.Id == OrgNode.RootId).Accessible);
        Assert.True(nodes.Single(n => n.Id == school.Id).Accessible);

        var grade = await CreateNodeAsync(admin, school.Id, "高一", OrgNodeKinds.Grade);
        var class1 = await CreateNodeAsync(admin, grade.Id, "1班", OrgNodeKinds.Class);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/v1/org/nodes/{school.Id}",
            new UpdateOrgNodeRequest("第一中学", OrgNodeKinds.School, 0), Ct)).StatusCode);

        await AssertProblemAsync(await admin.PostAsJsonAsync("/api/v1/org/nodes",
                new CreateOrgNodeRequest(other.Id, "高一", OrgNodeKinds.Grade), Ct),
            HttpStatusCode.Forbidden, "access_denied");
        // 不能删除或移走自己被授权管理的节点本身，也不能把子树中的节点移到授权范围之外。
        await AssertProblemAsync(await admin.DeleteAsync($"/api/v1/org/nodes/{school.Id}", Ct),
            HttpStatusCode.Forbidden, "access_denied");
        await AssertProblemAsync(await admin.PostAsJsonAsync($"/api/v1/org/nodes/{grade.Id}/move",
                new MoveOrgNodeRequest(other.Id), Ct),
            HttpStatusCode.Forbidden, "access_denied");

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/v1/org/nodes/{class1.Id}", Ct)).StatusCode);
        admin.Dispose();
    }

    [Fact]
    public async Task UsersWithoutGrantsSeeNothingAndCannotChangeAnything()
    {
        var (_, nobody) = await _factory.CreateUserClientAsync("nobody");

        Assert.Empty(await ListAsync(nobody));
        await AssertProblemAsync(await nobody.PostAsJsonAsync("/api/v1/org/nodes",
                new CreateOrgNodeRequest(OrgNode.RootId, "x", OrgNodeKinds.School), Ct),
            HttpStatusCode.Forbidden, "access_denied");
        nobody.Dispose();
    }

    [Fact]
    public async Task ManagesEnrollmentCodesWithPermission()
    {
        var school = await CreateNodeAsync(_root, OrgNode.RootId, "一中", OrgNodeKinds.School);
        var class1 = await CreateNodeAsync(_root, school.Id, "1班", OrgNodeKinds.Class);
        var (managerId, manager) = await _factory.CreateUserClientAsync("code-manager");
        await _factory.GrantAsync(managerId, school.Id, KernelPermissions.EnrollmentManage);
        var (orgOnlyId, orgOnly) = await _factory.CreateUserClientAsync("org-only");
        await _factory.GrantAsync(orgOnlyId, school.Id, KernelPermissions.OrgManage);

        var created = await manager.PostAsJsonAsync($"/api/v1/org/nodes/{class1.Id}/enrollment-codes",
            new CreateEnrollmentCodeRequest(true, MaxUses: 40, Note: "1班电脑"), Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var code = (await created.Content.ReadFromJsonAsync<EnrollmentCodeDto>(Ct))!;
        Assert.Matches("^[2-9A-Z]{4}-[2-9A-Z]{4}$", code.Code);
        Assert.True(code.IsUsable);
        Assert.Equal(40, code.MaxUses);

        var listed = await manager.GetFromJsonAsync<List<EnrollmentCodeDto>>(
            $"/api/v1/org/nodes/{class1.Id}/enrollment-codes", Ct);
        Assert.Equal(code.Id, Assert.Single(listed!).Id);

        await AssertProblemAsync(await orgOnly.GetAsync($"/api/v1/org/nodes/{class1.Id}/enrollment-codes", Ct),
            HttpStatusCode.Forbidden, "access_denied");
        await AssertProblemAsync(await orgOnly.PostAsync($"/api/v1/org/enrollment-codes/{code.Id}/revoke", null, Ct),
            HttpStatusCode.Forbidden, "access_denied");
        await AssertProblemAsync(await manager.PostAsJsonAsync($"/api/v1/org/nodes/{class1.Id}/enrollment-codes",
                new CreateEnrollmentCodeRequest(false, MaxUses: 0), Ct),
            HttpStatusCode.BadRequest, "enrollment_code_max_uses_invalid");

        Assert.Equal(HttpStatusCode.NoContent,
            (await manager.PostAsync($"/api/v1/org/enrollment-codes/{code.Id}/revoke", null, Ct)).StatusCode);
        var revoked = await manager.GetFromJsonAsync<List<EnrollmentCodeDto>>(
            $"/api/v1/org/nodes/{class1.Id}/enrollment-codes", Ct);
        Assert.False(Assert.Single(revoked!).IsUsable);
        manager.Dispose();
        orgOnly.Dispose();
    }
}
