using System.Net;
using System.Net.Http.Json;
using Aglaea.Kernel.Access;
using Aglaea.Kernel.Auditing;
using Aglaea.Kernel.Organization;
using Aglaea.Server.Auditing;
using Aglaea.Server.Organization;
using Aglaea.Server.Tests.Infrastructure;
using Aglaea.Testing;
using Microsoft.EntityFrameworkCore;
using static Aglaea.Server.Tests.Infrastructure.AuthApi;

namespace Aglaea.Server.Tests;

public sealed class OperationLogApiTests(PostgresFixture postgres) : IAsyncLifetime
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

    /// <summary>
    /// 日志在响应发出后写入，等待满足条件的日志出现。
    /// </summary>
    private async Task<OperationLog> WaitForLogAsync(Func<OperationLog, bool> predicate)
    {
        for (var i = 0; i < 50; i++)
        {
            var logs = await _factory.WithDbAsync(db => db.OperationLogs.AsNoTracking().ToListAsync(Ct));
            if (logs.FirstOrDefault(predicate) is { } log)
            {
                return log;
            }

            await Task.Delay(100, Ct);
        }

        throw new Xunit.Sdk.XunitException("没有找到符合条件的操作日志。");
    }

    private Task<List<OperationLog>> AllLogsAsync() =>
        _factory.WithDbAsync(db => db.OperationLogs.AsNoTracking().OrderBy(l => l.Timestamp).ToListAsync(Ct));

    [Fact]
    public async Task RecordsAdminMutationsButNotReads()
    {
        var setup = await WaitForLogAsync(l => l.Action == "Setup");
        Assert.Equal(RootUserName, setup.UserName);
        Assert.NotNull(setup.UserId);
        Assert.True(setup.Succeeded);

        var created = await _root.PostAsJsonAsync("/api/v1/org/nodes",
            new CreateOrgNodeRequest(OrgNode.RootId, "一中", OrgNodeKinds.School), Ct);
        var node = (await created.Content.ReadFromJsonAsync<OrgNodeDto>(Ct))!;
        await _root.GetAsync("/api/v1/org/nodes", Ct);
        var missing = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await _root.DeleteAsync($"/api/v1/org/nodes/{missing}", Ct)).StatusCode);

        var create = await WaitForLogAsync(l => l.Action == "CreateOrgNode");
        Assert.Equal(setup.UserId, create.UserId);
        Assert.Equal(RootUserName, create.UserName);
        Assert.Equal(OperationLog.KernelSource, create.Source);
        Assert.Equal("POST", create.Method);
        Assert.Equal("/api/v1/org/nodes", create.Path);
        Assert.Equal(201, create.StatusCode);
        Assert.True(create.Succeeded);
        Assert.Equal("创建节点", create.Summary);
        Assert.Equal("org", create.TargetType);

        var delete = await WaitForLogAsync(l => l.Action == "DeleteOrgNode");
        Assert.Equal(404, delete.StatusCode);
        Assert.False(delete.Succeeded);
        Assert.Equal(missing.ToString(), delete.TargetId);
        Assert.Contains(missing.ToString(), delete.RouteValues);

        Assert.DoesNotContain(await AllLogsAsync(), l => l.Method == "GET");
        Assert.NotEqual(Guid.Empty, node.Id);
    }

    [Fact]
    public async Task RecordsLoginAttemptsWithoutPasswords()
    {
        var userId = await _factory.CreateUserAsync("teacher", "user-password-1");
        using var anonymous = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await LoginAsync(anonymous, "teacher", "wrong-password-1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await LoginAsync(anonymous, "ghost", "whatever-password")).StatusCode);
        var tokens = await ReadTokensAsync(await LoginAsync(anonymous, "teacher", "user-password-1"));
        await anonymous.PostAsJsonAsync("/api/v1/auth/refresh", new { tokens.RefreshToken }, Ct);

        var failed = await WaitForLogAsync(l => l.Action == "Login" && l.UserId == userId && !l.Succeeded);
        Assert.Equal(401, failed.StatusCode);
        var unknown = await WaitForLogAsync(l => l.Action == "Login" && l.UserName == "ghost");
        Assert.Null(unknown.UserId);
        var succeeded = await WaitForLogAsync(l => l.Action == "Login" && l.UserId == userId && l.Succeeded);
        Assert.Equal("teacher", succeeded.UserName);

        var logs = await AllLogsAsync();
        // 刷新令牌是匿名请求，不记录；任何字段都不应包含密码。
        Assert.DoesNotContain(logs, l => l.Action == "RefreshToken");
        Assert.DoesNotContain(logs, l => (l.RouteValues ?? "").Contains("password")
                                        || (l.Summary ?? "").Contains("wrong-password-1"));
    }

    [Fact]
    public async Task QueryingLogsRequiresGlobalPermission()
    {
        var school = await (await _root.PostAsJsonAsync("/api/v1/org/nodes",
            new CreateOrgNodeRequest(OrgNode.RootId, "一中", OrgNodeKinds.School), Ct))
            .Content.ReadFromJsonAsync<OrgNodeDto>(Ct);
        var (auditorId, auditor) = await _factory.CreateUserClientAsync("auditor");
        await _factory.GrantAsync(auditorId, OrgNode.RootId, KernelPermissions.LogsRead);
        var (localId, local) = await _factory.CreateUserClientAsync("local");
        await _factory.GrantAsync(localId, school!.Id, KernelPermissions.LogsRead);
        await WaitForLogAsync(l => l.Action == "CreateOrgNode");

        await AssertProblemAsync(await local.GetAsync("/api/v1/operation-logs", Ct),
            HttpStatusCode.Forbidden, "access_denied");

        var page = await auditor.GetFromJsonAsync<OperationLogPageDto>(
            "/api/v1/operation-logs?action=CreateOrgNode", Ct);
        var log = Assert.Single(page!.Items);
        Assert.Equal(RootUserName, log.UserName);
        Assert.Equal(1, page.Total);

        var all = await auditor.GetFromJsonAsync<OperationLogPageDto>("/api/v1/operation-logs?limit=1", Ct);
        Assert.Single(all!.Items);
        Assert.True(all.Total >= 2);
        await AssertProblemAsync(await auditor.GetAsync("/api/v1/operation-logs?limit=0", Ct),
            HttpStatusCode.BadRequest, "operation_log_query_invalid");

        auditor.Dispose();
        local.Dispose();
    }
}
