using Aglaea.Plugins.ClassIsland.Core.Commands;
using Aglaea.Plugins.ClassIsland.Diagnostics.Data;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Auditing;
using Aglaea.PluginSdk.Clients;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Plugins.ClassIsland.Diagnostics.Api;

/// <summary>
/// 诊断插件的权限点。
/// </summary>
public static class DiagnosticsPermissions
{
    /// <summary>
    /// 拉取客户端配置与日志，查看和删除快照。
    /// </summary>
    public const string Pull = "classisland.diagnostics.pull";
}

/// <summary>
/// 拉取快照。
/// </summary>
/// <param name="Types">要拉取的类型（<c>ConfigTypes</c> 的名称）。</param>
public record PullSnapshotsRequest(List<string> Types);

/// <summary>
/// 拉取结果：Saved、Offline、Unsupported、Timeout。
/// </summary>
public record PullResultDto(string Type, string Status, DiagnosticSnapshotDto? Snapshot);

/// <summary>
/// 快照（不含内容）。
/// </summary>
public record DiagnosticSnapshotDto(Guid Id, Guid ClientId, string Type, int Length, DateTimeOffset CreatedAt,
    Guid? CreatedBy);

/// <summary>
/// 快照与内容。
/// </summary>
public record DiagnosticSnapshotDetailDto(Guid Id, Guid ClientId, string Type, int Length, DateTimeOffset CreatedAt,
    Guid? CreatedBy, string Content);

/// <summary>
/// 客户端诊断端点。
/// </summary>
/// <remarks>
/// 拉取与查看快照需要在客户端所属节点上拥有 <see cref="DiagnosticsPermissions.Pull"/>；已删除客户端的快照按拉取时的节点判断。
/// </remarks>
internal static class DiagnosticsEndpoints
{
    /// <summary>
    /// 每个客户端每种类型保留的快照数量。
    /// </summary>
    public const int KeepPerType = 20;

    private static readonly TimeSpan PullTimeout = TimeSpan.FromSeconds(30);

    public static void MapDiagnosticsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/v1/classisland/diagnostics").WithTags("ClassIsland");
        api.MapPost("/clients/{clientId:guid}/snapshots", PullAsync).WithName("PullClassIslandDiagnostics")
            .WithSummary("从客户端拉取配置与日志")
            .WithDescription($"请求在线客户端上传所选类型的内容并保存为快照，每种类型并行拉取，最多等待 30 秒。每个客户端每种类型只保留最近 {KeepPerType} 份。");
        api.MapGet("/clients/{clientId:guid}/snapshots", ListAsync).WithName("ListClassIslandDiagnosticSnapshots")
            .WithSummary("获取客户端的快照列表");
        api.MapGet("/snapshots/{id:guid}", GetAsync).WithName("GetClassIslandDiagnosticSnapshot")
            .WithSummary("获取快照内容");
        api.MapDelete("/snapshots/{id:guid}", DeleteAsync).WithName("DeleteClassIslandDiagnosticSnapshot")
            .WithSummary("删除快照");
    }

    private static async Task<Ok<List<PullResultDto>>> PullAsync(Guid clientId, PullSnapshotsRequest request,
        DiagnosticsDbContext db, IClientDirectory clients, ClientConfigRequests requests, IAccessControl access,
        IOperationLogScope operationLog, TimeProvider time, CancellationToken cancellationToken)
    {
        var client = await clients.GetAsync(clientId, cancellationToken)
                     ?? throw new DomainException(DomainErrorKind.NotFound, "client_not_found", "客户端不存在。");
        await access.EnsurePermissionAsync(DiagnosticsPermissions.Pull, client.OrgNodeId, cancellationToken);
        var types = request.Types.Distinct().Select(t => DiagnosticTypes.Parse(t)
                ?? throw new DomainException(DomainErrorKind.Invalid, "classisland_diagnostics_type_invalid",
                    $"不支持的类型：{t}。"))
            .ToList();
        if (types.Count == 0)
        {
            throw new DomainException(DomainErrorKind.Invalid, "classisland_diagnostics_type_invalid", "请选择要拉取的内容。");
        }

        var online = client.IsOnline && client.ApprovalState == ClientApprovalState.Approved;
        var pulls = types.Select(async type =>
        {
            if (!client.Capabilities.Contains(DiagnosticTypes.Capabilities[type]))
            {
                return (type, status: "Unsupported", content: (string?)null);
            }

            if (!online)
            {
                return (type, status: "Offline", content: null);
            }

            try
            {
                var content = await requests.RequestAsync(client.Cuid, type, PullTimeout, cancellationToken);
                return content == null ? (type, status: "Offline", content: null) : (type, status: "Saved", content);
            }
            catch (TimeoutException)
            {
                return (type, status: "Timeout", content: null);
            }
        }).ToList();

        var now = time.GetUtcNow();
        var results = new List<PullResultDto>();
        foreach (var (type, status, content) in await Task.WhenAll(pulls))
        {
            if (content == null)
            {
                results.Add(new PullResultDto(type.ToString(), status, null));
                continue;
            }

            var snapshot = new DiagnosticSnapshot
            {
                Id = Guid.NewGuid(),
                ClientId = client.ClientId,
                Cuid = client.Cuid,
                OrgNodeId = client.OrgNodeId,
                Type = type.ToString(),
                Content = content,
                Length = content.Length,
                CreatedAt = now,
                CreatedBy = access.UserId,
            };
            db.Snapshots.Add(snapshot);
            results.Add(new PullResultDto(snapshot.Type, status, snapshot.ToDto()));
        }

        await db.SaveChangesAsync(cancellationToken);
        foreach (var saved in results.Where(r => r.Snapshot != null))
        {
            var old = await db.Snapshots.Where(s => s.ClientId == client.ClientId && s.Type == saved.Type)
                .OrderByDescending(s => s.CreatedAt).Skip(KeepPerType).Select(s => s.Id).ToListAsync(cancellationToken);
            if (old.Count > 0)
            {
                await db.Snapshots.Where(s => old.Contains(s.Id)).ExecuteDeleteAsync(cancellationToken);
            }
        }

        operationLog.TargetType = "client";
        operationLog.TargetId = client.ClientId.ToString();
        operationLog.OrgNodeId = client.OrgNodeId;
        operationLog.Summary = $"拉取客户端诊断信息：{string.Join("、", types)}";
        return TypedResults.Ok(results);
    }

    private static async Task<Ok<List<DiagnosticSnapshotDto>>> ListAsync(Guid clientId, string? type,
        DiagnosticsDbContext db, IClientDirectory clients, IAccessControl access, CancellationToken cancellationToken)
    {
        var client = await clients.GetAsync(clientId, cancellationToken);
        if (client != null)
        {
            await access.EnsurePermissionAsync(DiagnosticsPermissions.Pull, client.OrgNodeId, cancellationToken);
        }
        else
        {
            await access.EnsureGlobalPermissionAsync(DiagnosticsPermissions.Pull, cancellationToken);
        }

        var query = db.Snapshots.AsNoTracking().Where(s => s.ClientId == clientId);
        if (!string.IsNullOrEmpty(type))
        {
            query = query.Where(s => s.Type == type);
        }

        var items = await query.OrderByDescending(s => s.CreatedAt)
            .Select(s => new DiagnosticSnapshotDto(s.Id, s.ClientId, s.Type, s.Length, s.CreatedAt, s.CreatedBy))
            .ToListAsync(cancellationToken);
        return TypedResults.Ok(items);
    }

    private static async Task<Ok<DiagnosticSnapshotDetailDto>> GetAsync(Guid id, DiagnosticsDbContext db,
        IAccessControl access, CancellationToken cancellationToken)
    {
        var s = await FindAsync(id, db, access, cancellationToken);
        return TypedResults.Ok(new DiagnosticSnapshotDetailDto(s.Id, s.ClientId, s.Type, s.Length, s.CreatedAt,
            s.CreatedBy, s.Content));
    }

    private static async Task<NoContent> DeleteAsync(Guid id, DiagnosticsDbContext db, IAccessControl access,
        IOperationLogScope operationLog, CancellationToken cancellationToken)
    {
        var s = await FindAsync(id, db, access, cancellationToken);
        db.Snapshots.Remove(s);
        await db.SaveChangesAsync(cancellationToken);
        operationLog.TargetType = "classisland.diagnostics.snapshot";
        operationLog.TargetId = id.ToString();
        operationLog.OrgNodeId = s.OrgNodeId;
        operationLog.Summary = $"删除客户端诊断快照：{s.Type}";
        return TypedResults.NoContent();
    }

    private static async Task<DiagnosticSnapshot> FindAsync(Guid id, DiagnosticsDbContext db, IAccessControl access,
        CancellationToken cancellationToken)
    {
        var snapshot = await db.Snapshots.FindAsync([id], cancellationToken);
        // 没有权限时也按不存在处理，不暴露快照是否存在。
        if (snapshot == null ||
            !await access.HasPermissionAsync(DiagnosticsPermissions.Pull, snapshot.OrgNodeId, cancellationToken))
        {
            throw new DomainException(DomainErrorKind.NotFound, "classisland_diagnostics_snapshot_not_found",
                "快照不存在。");
        }

        return snapshot;
    }

    private static DiagnosticSnapshotDto ToDto(this DiagnosticSnapshot s) =>
        new(s.Id, s.ClientId, s.Type, s.Length, s.CreatedAt, s.CreatedBy);
}
