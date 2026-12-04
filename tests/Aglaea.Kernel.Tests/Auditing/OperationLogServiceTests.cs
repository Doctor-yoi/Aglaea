using Aglaea.Kernel.Auditing;
using Aglaea.Kernel.Data;
using Aglaea.PluginSdk;
using Aglaea.Testing;

namespace Aglaea.Kernel.Tests.Auditing;

public sealed class OperationLogServiceTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Start = new(2026, 9, 1, 8, 0, 0, TimeSpan.Zero);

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

    private OperationLogService NewService()
    {
        var db = _createDb();
        _contexts.Add(db);
        return new OperationLogService(db);
    }

    private static OperationLog Log(int minutes, string action, Guid? userId = null, bool succeeded = true,
        string? targetId = null) => new()
    {
        Timestamp = Start.AddMinutes(minutes),
        UserId = userId,
        Action = action,
        Method = "POST",
        Path = "/api/v1/test",
        StatusCode = succeeded ? 200 : 403,
        Succeeded = succeeded,
        TargetId = targetId,
    };

    [Fact]
    public async Task QueriesLogsNewestFirstWithFilters()
    {
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        foreach (var log in new[]
                 {
                     Log(0, "CreateOrgNode", alice, targetId: "n1"),
                     Log(1, "ApproveClient", alice, targetId: "c1"),
                     Log(2, "ApproveClient", bob, succeeded: false, targetId: "c2"),
                     Log(3, "DeleteClient", bob, targetId: "c1"),
                 })
        {
            await NewService().WriteAsync(log, Ct);
        }

        async Task<List<string>> Actions(OperationLogQuery query) =>
            (await NewService().QueryAsync(query, Ct)).Items.Select(l => $"{l.Action}@{l.Timestamp.Minute}").ToList();

        Assert.Equal(["DeleteClient@3", "ApproveClient@2", "ApproveClient@1", "CreateOrgNode@0"],
            await Actions(new OperationLogQuery()));
        Assert.Equal(["ApproveClient@1", "CreateOrgNode@0"], await Actions(new OperationLogQuery(UserId: alice)));
        Assert.Equal(["ApproveClient@2", "ApproveClient@1"], await Actions(new OperationLogQuery(Action: "ApproveClient")));
        Assert.Equal(["ApproveClient@2"], await Actions(new OperationLogQuery(Succeeded: false)));
        Assert.Equal(["DeleteClient@3", "ApproveClient@1"], await Actions(new OperationLogQuery(TargetId: "c1")));
        Assert.Equal(["ApproveClient@2", "ApproveClient@1"],
            await Actions(new OperationLogQuery(From: Start.AddMinutes(1), To: Start.AddMinutes(3))));

        var page = await NewService().QueryAsync(new OperationLogQuery(Offset: 1, Limit: 2), Ct);
        Assert.Equal(4, page.Total);
        Assert.Equal(2, page.Items.Count);

        var error = await Assert.ThrowsAsync<DomainException>(() =>
            NewService().QueryAsync(new OperationLogQuery(Limit: OperationLogService.MaxPageSize + 1), Ct));
        Assert.Equal("operation_log_query_invalid", error.Code);
    }

    [Fact]
    public async Task TruncatesLongFields()
    {
        var log = Log(0, new string('a', 300));
        log.Summary = new string('说', 1000);
        log.Path = "/" + new string('p', 1000);

        await NewService().WriteAsync(log, Ct);

        var stored = Assert.Single((await NewService().QueryAsync(new OperationLogQuery(), Ct)).Items);
        Assert.Equal(OperationLog.MaxActionLength, stored.Action.Length);
        Assert.Equal(OperationLog.MaxSummaryLength, stored.Summary!.Length);
        Assert.Equal(OperationLog.MaxPathLength, stored.Path.Length);
        Assert.NotEqual(Guid.Empty, stored.Id);
    }

    [Fact]
    public async Task DeletesLogsOlderThanCutoff()
    {
        await NewService().WriteAsync(Log(0, "Old"), Ct);
        await NewService().WriteAsync(Log(10, "Kept"), Ct);

        Assert.Equal(1, await NewService().DeleteOlderThanAsync(Start.AddMinutes(5), Ct));

        Assert.Equal(["Kept"], (await NewService().QueryAsync(new OperationLogQuery(), Ct)).Items.Select(l => l.Action));
    }
}
