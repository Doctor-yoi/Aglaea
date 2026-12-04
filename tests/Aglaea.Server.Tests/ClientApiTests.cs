using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Aglaea.Kernel.Access;
using Aglaea.Kernel.Data;
using Aglaea.Kernel.Organization;
using Aglaea.PluginSdk.Clients;
using Aglaea.Server.Clients;
using Aglaea.Server.Tests.Infrastructure;
using Aglaea.Testing;
using Microsoft.Extensions.DependencyInjection;
using static Aglaea.Server.Tests.Infrastructure.AuthApi;

namespace Aglaea.Server.Tests;

public sealed class ClientApiTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Binding = "classisland-v3";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly AglaeaServerFactory _factory = new(postgres);
    private HttpClient _root = null!;
    private OrgNode _class1 = null!;
    private OrgNode _class2 = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        using var client = _factory.CreateClient();
        _root = _factory.CreateClient((await SetupAsync(client)).AccessToken);
        (_class1, _class2) = await _factory.WithScopeAsync(async services =>
        {
            var org = services.GetRequiredService<OrgService>();
            var grade = await org.CreateAsync(OrgNode.RootId, "高一", OrgNodeKinds.Grade, cancellationToken: Ct);
            return (await org.CreateAsync(grade.Id, "1班", OrgNodeKinds.Class, cancellationToken: Ct),
                await org.CreateAsync(grade.Id, "2班", OrgNodeKinds.Class, cancellationToken: Ct));
        });
    }

    public async ValueTask DisposeAsync()
    {
        _root.Dispose();
        await _factory.DisposeAsync();
    }

    /// <summary>
    /// 通过客户端登记表注册一个客户端（模拟绑定插件的调用）。
    /// </summary>
    private Task<ClientRegistrationResult> RegisterAsync(OrgNode? node, string computerName,
        bool requiresApproval = false, string? serial = null, string[]? capabilities = null) =>
        _factory.WithScopeAsync(async services =>
        {
            string? code = null;
            if (node != null)
            {
                code = (await services.GetRequiredService<EnrollmentCodeService>()
                    .CreateAsync(node.Id, requiresApproval, cancellationToken: Ct)).Code;
            }

            return await services.GetRequiredService<IClientRegistry>().RegisterAsync(
                new ClientRegistrationRequest(Binding, Guid.NewGuid(), code, "10.0.0.8",
                    new ClientInfo { ComputerName = computerName, MachineSerial = serial, ClientVersion = "2.1.0.0" },
                    capabilities), Ct);
        });

    private Task<ClientSessionHandle> GoOnlineAsync(Guid clientId) =>
        _factory.WithScopeAsync(async services =>
        {
            var cuid = services.GetRequiredService<AglaeaDbContext>().Clients.Single(c => c.Id == clientId).Cuid;
            return await services.GetRequiredService<IClientRegistry>().OpenSessionAsync(Binding, cuid, null, Ct);
        });

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>(Json, Ct))!;
    }

    private static async Task<ClientPageDto> ListAsync(HttpClient client, string query = "") =>
        await ReadAsync<ClientPageDto>(await client.GetAsync("/api/v1/clients" + query, Ct));

    [Fact]
    public async Task RootListsAndManagesClients()
    {
        var a = await RegisterAsync(_class1, "CLASS1-A", capabilities: ["notify", "screenshot"]);
        var b = await RegisterAsync(_class1, "CLASS1-B");
        var pending = await RegisterAsync(null, "NEW-PC");
        var session = await GoOnlineAsync(a.ClientId);

        var all = await ListAsync(_root);
        Assert.Equal(3, all.Total);
        Assert.Equal(["CLASS1-A", "CLASS1-B", "NEW-PC"], all.Items.Select(c => c.ComputerName));
        Assert.True(all.Items[0].IsOnline);
        Assert.False(all.Items[1].IsOnline);
        Assert.Equal(OrgNode.RootId, all.Items[2].OrgNodeId);

        var pendingPage = await ListAsync(_root, "?approvalState=Pending");
        Assert.Equal(pending.ClientId, Assert.Single(pendingPage.Items).Id);
        Assert.Equal(ClientApprovalState.Pending, pendingPage.Items[0].ApprovalState);
        Assert.Equal(["CLASS1-A"], (await ListAsync(_root, "?online=true")).Items.Select(c => c.ComputerName));
        Assert.Equal(2, (await ListAsync(_root, $"?orgNodeId={_class1.Id}")).Total);
        Assert.Equal(["CLASS1-B"], (await ListAsync(_root, "?search=1-b")).Items.Select(c => c.ComputerName));
        Assert.Equal(["CLASS1-B", "NEW-PC"],
            (await ListAsync(_root, "?offset=1&limit=2")).Items.Select(c => c.ComputerName));

        var detail = await ReadAsync<ClientDetailDto>(await _root.GetAsync($"/api/v1/clients/{a.ClientId}", Ct));
        Assert.Equal("2.1.0.0", detail.Client.ClientVersion);
        Assert.Equal("CLASS1-A", detail.Info!.ComputerName);
        Assert.Equal(["notify", "screenshot"], detail.Capabilities);
        Assert.NotNull(detail.SessionOpenedAt);
        Assert.NotNull(detail.EnrollmentCodeId);

        var capabilities = await ReadAsync<ClientCapabilitiesDto>(
            await _root.GetAsync($"/api/v1/clients/{a.ClientId}/capabilities", Ct));
        Assert.True(capabilities.IsOnline);
        Assert.Equal(["notify", "screenshot"], capabilities.Capabilities);

        var updated = await ReadAsync<ClientDto>(await _root.PutAsJsonAsync($"/api/v1/clients/{a.ClientId}",
            new UpdateClientRequest("讲台电脑", "三楼"), Ct));
        Assert.Equal("讲台电脑", updated.DisplayName);
        Assert.Equal("三楼", updated.Note);

        var approved = await ReadAsync<ClientDto>(
            await _root.PostAsync($"/api/v1/clients/{pending.ClientId}/approve", null, Ct));
        Assert.Equal(ClientApprovalState.Approved, approved.ApprovalState);

        var moved = await ReadAsync<ClientDto>(await _root.PostAsJsonAsync($"/api/v1/clients/{pending.ClientId}/move",
            new MoveClientRequest(_class2.Id), Ct));
        Assert.Equal(_class2.Id, moved.OrgNodeId);

        var rejected = await ReadAsync<ClientDto>(
            await _root.PostAsync($"/api/v1/clients/{a.ClientId}/reject", null, Ct));
        Assert.Equal(ClientApprovalState.Rejected, rejected.ApprovalState);
        Assert.False(rejected.IsOnline);
        Assert.False(await _factory.WithScopeAsync(services =>
            Task.FromResult(services.GetRequiredService<IClientRegistry>().Heartbeat(session.SessionId))));

        Assert.Equal(HttpStatusCode.NoContent, (await _root.DeleteAsync($"/api/v1/clients/{b.ClientId}", Ct)).StatusCode);
        await AssertProblemAsync(await _root.GetAsync($"/api/v1/clients/{b.ClientId}", Ct),
            HttpStatusCode.NotFound, "client_not_found");
        await AssertProblemAsync(await _root.PostAsJsonAsync($"/api/v1/clients/{pending.ClientId}/move",
            new MoveClientRequest(Guid.NewGuid()), Ct), HttpStatusCode.NotFound, "org_node_not_found");
        await AssertProblemAsync(await _root.GetAsync("/api/v1/clients?limit=0", Ct),
            HttpStatusCode.BadRequest, "client_query_invalid");
    }

    [Fact]
    public async Task UsersSeeAndManageOnlyPermittedClients()
    {
        var inClass1 = await RegisterAsync(_class1, "CLASS1-A");
        var inClass2 = await RegisterAsync(_class2, "CLASS2-A");
        var (readerId, reader) = await _factory.CreateUserClientAsync("reader");
        await _factory.GrantAsync(readerId, _class1.Id, KernelPermissions.ClientsRead);
        var (managerId, manager) = await _factory.CreateUserClientAsync("manager");
        await _factory.GrantAsync(managerId, _class1.Id, KernelPermissions.ClientsRead, KernelPermissions.ClientsManage);
        var (_, nobody) = await _factory.CreateUserClientAsync("nobody");

        Assert.Equal([inClass1.ClientId], (await ListAsync(reader)).Items.Select(c => c.Id));
        Assert.Empty((await ListAsync(reader, $"?orgNodeId={_class2.Id}")).Items);
        Assert.Equal(0, (await ListAsync(nobody)).Total);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync($"/api/v1/clients/{inClass1.ClientId}", Ct)).StatusCode);
        await AssertProblemAsync(await reader.GetAsync($"/api/v1/clients/{inClass2.ClientId}", Ct),
            HttpStatusCode.Forbidden, "access_denied");
        await AssertProblemAsync(await reader.PutAsJsonAsync($"/api/v1/clients/{inClass1.ClientId}",
            new UpdateClientRequest("x", null), Ct), HttpStatusCode.Forbidden, "access_denied");

        Assert.Equal(HttpStatusCode.OK, (await manager.PutAsJsonAsync($"/api/v1/clients/{inClass1.ClientId}",
            new UpdateClientRequest("x", null), Ct)).StatusCode);
        // 移动客户端需要在目标节点上也拥有管理权限。
        await AssertProblemAsync(await manager.PostAsJsonAsync($"/api/v1/clients/{inClass1.ClientId}/move",
            new MoveClientRequest(_class2.Id), Ct), HttpStatusCode.Forbidden, "access_denied");
        await AssertProblemAsync(await manager.DeleteAsync($"/api/v1/clients/{inClass2.ClientId}", Ct),
            HttpStatusCode.Forbidden, "access_denied");

        Assert.Equal(HttpStatusCode.OK,
            (await reader.GetAsync($"/api/v1/org/nodes/{_class1.Id}/client-summary", Ct)).StatusCode);
        await AssertProblemAsync(await reader.GetAsync($"/api/v1/org/nodes/{OrgNode.RootId}/client-summary", Ct),
            HttpStatusCode.Forbidden, "access_denied");

        reader.Dispose();
        manager.Dispose();
        nobody.Dispose();
    }

    [Fact]
    public async Task DetectsAndMergesReinstalledClients()
    {
        var old = await RegisterAsync(_class1, "CLASS1-A", serial: "PF2ABC12");
        await _root.PutAsJsonAsync($"/api/v1/clients/{old.ClientId}", new UpdateClientRequest("讲台电脑", null), Ct);
        var reinstalled = await RegisterAsync(null, "CLASS1-A", serial: "PF2ABC12");
        await RegisterAsync(_class2, "OTHER", serial: "PF2XYZ99");

        var listed = (await ListAsync(_root)).Items.ToDictionary(c => c.Id);
        Assert.True(listed[old.ClientId].HasSuspectedDuplicates);
        Assert.True(listed[reinstalled.ClientId].HasSuspectedDuplicates);
        Assert.Equal(1, listed.Values.Count(c => !c.HasSuspectedDuplicates));

        var duplicates = await ReadAsync<List<ClientDto>>(
            await _root.GetAsync($"/api/v1/clients/{reinstalled.ClientId}/duplicates", Ct));
        Assert.Equal(old.ClientId, Assert.Single(duplicates).Id);

        var merged = await ReadAsync<ClientDto>(await _root.PostAsJsonAsync(
            $"/api/v1/clients/{reinstalled.ClientId}/merge", new MergeClientRequest(old.ClientId), Ct));

        Assert.Equal(reinstalled.ClientId, merged.Id);
        Assert.Equal(_class1.Id, merged.OrgNodeId);
        Assert.Equal("讲台电脑", merged.DisplayName);
        Assert.Equal(ClientApprovalState.Approved, merged.ApprovalState);
        Assert.False(merged.HasSuspectedDuplicates);
        await AssertProblemAsync(await _root.GetAsync($"/api/v1/clients/{old.ClientId}", Ct),
            HttpStatusCode.NotFound, "client_not_found");
        await AssertProblemAsync(await _root.PostAsJsonAsync($"/api/v1/clients/{merged.Id}/merge",
            new MergeClientRequest(merged.Id), Ct), HttpStatusCode.BadRequest, "client_merge_same");
    }

    [Fact]
    public async Task SummarizesNodeClients()
    {
        var a = await RegisterAsync(_class1, "A", capabilities: ["notify", "screenshot"]);
        await RegisterAsync(_class2, "B", capabilities: ["notify"]);
        await RegisterAsync(_class2, "C", requiresApproval: true, capabilities: ["notify"]);
        await RegisterAsync(null, "D", capabilities: ["notify"]);
        await GoOnlineAsync(a.ClientId);
        var summary = await ReadAsync<ClientSummaryDto>(await _root.GetAsync(
            $"/api/v1/org/nodes/{_class1.ParentId}/client-summary", Ct));

        Assert.Equal(3, summary.Total);
        Assert.Equal(2, summary.Approved);
        Assert.Equal(1, summary.Pending);
        Assert.Equal(1, summary.Online);
        Assert.Equal(new Dictionary<string, int> { ["notify"] = 2, ["screenshot"] = 1 }, summary.Capabilities);
    }

    [Fact]
    public async Task RequiresAuthentication()
    {
        using var anonymous = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/clients", Ct)).StatusCode);
    }
}
