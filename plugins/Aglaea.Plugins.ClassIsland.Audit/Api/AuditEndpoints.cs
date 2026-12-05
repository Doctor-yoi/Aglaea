using System.Text.Json.Nodes;
using Aglaea.Plugins.ClassIsland.Audit.Data;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Clients;
using Aglaea.PluginSdk.Organization;
using ClassIsland.Shared.Protobuf.Enum;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Plugins.ClassIsland.Audit.Api;

/// <summary>
/// 审计插件的权限点。
/// </summary>
public static class AuditPermissions
{
    /// <summary>
    /// 查看客户端审计事件。
    /// </summary>
    public const string Read = "classisland.audit.read";
}

/// <summary>
/// 客户端审计事件。
/// </summary>
/// <param name="ClientName">客户端的显示名称或计算机名，客户端已删除时为 null。</param>
/// <param name="Details">事件内容，没有内容时为 null。</param>
public record AuditRecordDto(
    long Id,
    Guid ClientId,
    Guid Cuid,
    Guid OrgNodeId,
    string? ClientName,
    string Event,
    JsonNode? Details,
    DateTimeOffset Timestamp,
    DateTimeOffset ReceivedAt);

/// <summary>
/// 一页审计事件。
/// </summary>
/// <param name="NextBeforeId">下一页的 beforeId，没有更多时为 null。</param>
public record AuditPageDto(List<AuditRecordDto> Items, long? NextBeforeId);

/// <summary>
/// 客户端审计的查询端点。
/// </summary>
/// <remarks>
/// 按事件发生时客户端所属的节点判断权限：只返回当前用户拥有 <see cref="AuditPermissions.Read"/> 的子树中的事件。
/// </remarks>
internal static class AuditEndpoints
{
    public static void MapAuditEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/api/v1/classisland/audit").WithTags("ClassIsland")
            .MapGet("", ListAsync).WithName("ListClassIslandAuditRecords").WithSummary("查询客户端审计事件")
            .WithDescription("按收到的顺序倒序返回审计事件，可按节点（含子节点）、客户端、事件类型和事件时间筛选；用 beforeId 翻页。");
    }

    private static async Task<Ok<AuditPageDto>> ListAsync(AuditDbContext db, IAccessControl access,
        IOrgDirectory org, IClientDirectory clients, Guid? orgNodeId, Guid? clientId, string? @event,
        DateTimeOffset? from, DateTimeOffset? to, long? beforeId, int? limit, CancellationToken cancellationToken)
    {
        var query = db.Records.AsNoTracking();
        if (orgNodeId is { } nodeId)
        {
            await access.EnsurePermissionAsync(AuditPermissions.Read, nodeId, cancellationToken);
            var subtree = await org.GetSubtreeIdsAsync(nodeId, cancellationToken);
            query = query.Where(r => subtree.Contains(r.OrgNodeId));
        }
        else if (!await access.HasGlobalPermissionAsync(AuditPermissions.Read, cancellationToken))
        {
            var roots = await access.GetPermittedSubtreesAsync(AuditPermissions.Read, cancellationToken);
            if (roots.Count == 0)
            {
                throw new DomainException(DomainErrorKind.Forbidden, "access_denied", "没有查看客户端审计的权限。");
            }

            var nodes = new HashSet<Guid>();
            foreach (var root in roots)
            {
                nodes.UnionWith(await org.GetSubtreeIdsAsync(root, cancellationToken));
            }

            var nodeList = nodes.ToList();
            query = query.Where(r => nodeList.Contains(r.OrgNodeId));
        }

        if (clientId is { } cid)
        {
            query = query.Where(r => r.ClientId == cid);
        }

        if (!string.IsNullOrEmpty(@event))
        {
            if (!Enum.TryParse<AuditEvents>(@event, out var parsed) || !Enum.IsDefined(parsed))
            {
                throw new DomainException(DomainErrorKind.Invalid, "classisland_audit_event_invalid", "未知的事件类型。");
            }

            var name = parsed.ToString();
            query = query.Where(r => r.Event == name);
        }

        if (from is { } f)
        {
            var utc = f.ToUniversalTime();
            query = query.Where(r => r.Timestamp >= utc);
        }

        if (to is { } t)
        {
            var utc = t.ToUniversalTime();
            query = query.Where(r => r.Timestamp < utc);
        }

        if (beforeId is { } before)
        {
            query = query.Where(r => r.Id < before);
        }

        var take = Math.Clamp(limit ?? 50, 1, 200);
        var records = await query.OrderByDescending(r => r.Id).Take(take + 1).ToListAsync(cancellationToken);
        var hasMore = records.Count > take;
        if (hasMore)
        {
            records.RemoveAt(take);
        }

        var names = new Dictionary<Guid, string?>();
        foreach (var id in records.Select(r => r.ClientId).Distinct())
        {
            var client = await clients.GetAsync(id, cancellationToken);
            names[id] = client == null ? null : client.DisplayName ?? client.ComputerName ?? client.Cuid.ToString();
        }

        var items = records.Select(r => new AuditRecordDto(r.Id, r.ClientId, r.Cuid, r.OrgNodeId, names[r.ClientId],
            r.Event, r.Details == null ? null : JsonNode.Parse(r.Details), r.Timestamp, r.ReceivedAt)).ToList();
        return TypedResults.Ok(new AuditPageDto(items, hasMore ? records[^1].Id : null));
    }
}
