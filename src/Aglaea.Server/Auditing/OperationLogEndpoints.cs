using Aglaea.Kernel.Access;
using Aglaea.Kernel.Auditing;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Aglaea.Server.Auditing;

/// <summary>
/// 操作日志。
/// </summary>
/// <param name="Id">日志 ID。</param>
/// <param name="Timestamp">操作时间。</param>
/// <param name="UserId">操作者 ID。</param>
/// <param name="UserName">操作者用户名。登录失败时为尝试登录的用户名。</param>
/// <param name="Source">来源：kernel 或插件 ID。</param>
/// <param name="Action">操作（端点名称）。</param>
/// <param name="Method">HTTP 方法。</param>
/// <param name="Path">请求路径。</param>
/// <param name="StatusCode">响应状态码。</param>
/// <param name="Succeeded">是否成功。</param>
/// <param name="OrgNodeId">操作涉及的节点。</param>
/// <param name="TargetType">操作对象类型。</param>
/// <param name="TargetId">操作对象 ID。</param>
/// <param name="Summary">操作说明。</param>
/// <param name="RemoteIp">客户端 IP。</param>
/// <param name="UserAgent">User-Agent。</param>
/// <param name="DurationMs">处理耗时（毫秒）。</param>
public record OperationLogDto(
    Guid Id,
    DateTimeOffset Timestamp,
    Guid? UserId,
    string? UserName,
    string Source,
    string Action,
    string Method,
    string Path,
    int StatusCode,
    bool Succeeded,
    Guid? OrgNodeId,
    string? TargetType,
    string? TargetId,
    string? Summary,
    string? RemoteIp,
    string? UserAgent,
    int DurationMs)
{
    internal static OperationLogDto From(OperationLog log) =>
        new(log.Id, log.Timestamp, log.UserId, log.UserName, log.Source, log.Action, log.Method, log.Path,
            log.StatusCode, log.Succeeded, log.OrgNodeId, log.TargetType, log.TargetId, log.Summary, log.RemoteIp,
            log.UserAgent, log.DurationMs);
}

/// <summary>
/// 操作日志列表。
/// </summary>
public record OperationLogPageDto(IReadOnlyList<OperationLogDto> Items, int Total);

/// <summary>
/// 操作日志查询参数。
/// </summary>
/// <param name="UserId">操作者。</param>
/// <param name="Source">来源。</param>
/// <param name="Action">操作。</param>
/// <param name="TargetId">操作对象 ID。</param>
/// <param name="Succeeded">是否成功。</param>
/// <param name="From">起始时间（含）。</param>
/// <param name="To">结束时间（不含）。</param>
/// <param name="Offset">跳过的条数，默认 0。</param>
/// <param name="Limit">返回的最大条数，默认 50，最大 500。</param>
public record OperationLogListQuery(
    Guid? UserId,
    string? Source,
    string? Action,
    string? TargetId,
    bool? Succeeded,
    DateTimeOffset? From,
    DateTimeOffset? To,
    int? Offset,
    int? Limit);

/// <summary>
/// 操作日志端点。
/// </summary>
public static class OperationLogEndpoints
{
    public static void MapOperationLogEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGet("/operation-logs", ListAsync).WithTags("OperationLogs").WithName("ListOperationLogs")
            .WithSummary("查询操作日志").WithDescription("按时间倒序返回管理操作记录。需要查看操作日志的全局权限。");
    }

    private static async Task<Ok<OperationLogPageDto>> ListAsync([AsParameters] OperationLogListQuery query,
        OperationLogService logs, AccessControl access, CancellationToken cancellationToken)
    {
        await access.EnsureGlobalPermissionAsync(KernelPermissions.LogsRead, cancellationToken);
        var page = await logs.QueryAsync(new OperationLogQuery(query.UserId, query.Source, query.Action,
            query.TargetId, query.Succeeded, query.From, query.To, query.Offset ?? 0, query.Limit ?? 50),
            cancellationToken);
        return TypedResults.Ok(new OperationLogPageDto(page.Items.Select(OperationLogDto.From).ToList(), page.Total));
    }
}
