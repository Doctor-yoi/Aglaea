using Aglaea.Kernel.Data;
using Aglaea.PluginSdk;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Kernel.Auditing;

/// <summary>
/// 操作日志查询条件。
/// </summary>
/// <param name="UserId">操作者。</param>
/// <param name="Source">来源。</param>
/// <param name="Action">操作。</param>
/// <param name="TargetId">操作对象 ID。</param>
/// <param name="Succeeded">是否成功。</param>
/// <param name="From">起始时间（含）。</param>
/// <param name="To">结束时间（不含）。</param>
/// <param name="Offset">跳过的条数。</param>
/// <param name="Limit">返回的最大条数，1 到 <see cref="OperationLogService.MaxPageSize"/>。</param>
public record OperationLogQuery(
    Guid? UserId = null,
    string? Source = null,
    string? Action = null,
    string? TargetId = null,
    bool? Succeeded = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    int Offset = 0,
    int Limit = 50);

/// <summary>
/// 操作日志查询结果。
/// </summary>
public record OperationLogPage(IReadOnlyList<OperationLog> Items, int Total);

/// <summary>
/// 操作日志的写入、查询与清理。
/// </summary>
public sealed class OperationLogService(AglaeaDbContext db)
{
    /// <summary>
    /// 每页最多返回的日志条数。
    /// </summary>
    public const int MaxPageSize = 500;

    /// <summary>
    /// 写入一条日志。过长的字段会被截断。
    /// </summary>
    public async Task WriteAsync(OperationLog log, CancellationToken cancellationToken = default)
    {
        if (log.Id == Guid.Empty)
        {
            log.Id = Guid.CreateVersion7(log.Timestamp);
        }

        log.UserName = Truncate(log.UserName, OperationLog.MaxUserNameLength);
        log.Source = Truncate(log.Source, OperationLog.MaxSourceLength) ?? OperationLog.KernelSource;
        log.Action = Truncate(log.Action, OperationLog.MaxActionLength) ?? "";
        log.Path = Truncate(log.Path, OperationLog.MaxPathLength) ?? "";
        log.TargetType = Truncate(log.TargetType, OperationLog.MaxTargetTypeLength);
        log.TargetId = Truncate(log.TargetId, OperationLog.MaxTargetIdLength);
        log.Summary = Truncate(log.Summary, OperationLog.MaxSummaryLength);
        log.UserAgent = Truncate(log.UserAgent, OperationLog.MaxUserAgentLength);
        log.RemoteIp = Truncate(log.RemoteIp, 64);
        db.OperationLogs.Add(log);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// 查询日志，按时间倒序排列。
    /// </summary>
    /// <exception cref="DomainException">分页参数无效。</exception>
    public async Task<OperationLogPage> QueryAsync(OperationLogQuery query,
        CancellationToken cancellationToken = default)
    {
        if (query.Offset < 0 || query.Limit is < 1 or > MaxPageSize)
        {
            throw new DomainException(DomainErrorKind.Invalid, "operation_log_query_invalid", "分页参数无效。");
        }

        var logs = db.OperationLogs.AsNoTracking();
        if (query.UserId is { } userId)
        {
            logs = logs.Where(l => l.UserId == userId);
        }

        if (!string.IsNullOrWhiteSpace(query.Source))
        {
            logs = logs.Where(l => l.Source == query.Source);
        }

        if (!string.IsNullOrWhiteSpace(query.Action))
        {
            logs = logs.Where(l => l.Action == query.Action);
        }

        if (!string.IsNullOrWhiteSpace(query.TargetId))
        {
            logs = logs.Where(l => l.TargetId == query.TargetId);
        }

        if (query.Succeeded is { } succeeded)
        {
            logs = logs.Where(l => l.Succeeded == succeeded);
        }

        if (query.From is { } from)
        {
            var fromUtc = from.ToUniversalTime();
            logs = logs.Where(l => l.Timestamp >= fromUtc);
        }

        if (query.To is { } to)
        {
            var toUtc = to.ToUniversalTime();
            logs = logs.Where(l => l.Timestamp < toUtc);
        }

        var total = await logs.CountAsync(cancellationToken);
        var items = await logs.OrderByDescending(l => l.Timestamp).ThenByDescending(l => l.Id)
            .Skip(query.Offset).Take(query.Limit)
            .ToListAsync(cancellationToken);
        return new OperationLogPage(items, total);
    }

    /// <summary>
    /// 删除早于指定时间的日志。
    /// </summary>
    /// <returns>删除的条数。</returns>
    public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default)
    {
        var cutoffUtc = cutoff.ToUniversalTime();
        return db.OperationLogs.Where(l => l.Timestamp < cutoffUtc).ExecuteDeleteAsync(cancellationToken);
    }

    private static string? Truncate(string? value, int maxLength) =>
        string.IsNullOrEmpty(value) ? null : value.Length <= maxLength ? value : value[..maxLength];
}
