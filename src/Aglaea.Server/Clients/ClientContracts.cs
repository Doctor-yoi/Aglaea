using Aglaea.Kernel.Clients;
using Aglaea.PluginSdk.Clients;

namespace Aglaea.Server.Clients;

/// <summary>
/// 客户端列表项。
/// </summary>
/// <param name="Id">客户端 ID。</param>
/// <param name="Cuid">客户端唯一 ID。</param>
/// <param name="BindingId">最近一次使用的绑定，如 classisland-v2。</param>
/// <param name="OrgNodeId">所属节点 ID。</param>
/// <param name="DisplayName">管理员设置的显示名称。</param>
/// <param name="Note">管理员备注。</param>
/// <param name="ComputerName">计算机名称。</param>
/// <param name="ClientVersion">客户端版本。</param>
/// <param name="ApprovalState">审批状态。</param>
/// <param name="IsOnline">是否在线。</param>
/// <param name="LastIp">最近一次连接的 IP。</param>
/// <param name="LastSeenAt">最近一次通信时间。</param>
/// <param name="RegisteredAt">注册时间。</param>
/// <param name="HasSuspectedDuplicates">是否存在硬件指纹相同的其它客户端（疑似重装）。</param>
public record ClientDto(
    Guid Id,
    Guid Cuid,
    string BindingId,
    Guid OrgNodeId,
    string? DisplayName,
    string? Note,
    string? ComputerName,
    string? ClientVersion,
    ClientApprovalState ApprovalState,
    bool IsOnline,
    string? LastIp,
    DateTimeOffset? LastSeenAt,
    DateTimeOffset RegisteredAt,
    bool HasSuspectedDuplicates)
{
    internal static ClientDto From(Client client, bool isOnline, bool hasSuspectedDuplicates) =>
        new(client.Id, client.Cuid, client.BindingId, client.OrgNodeId, client.DisplayName, client.Note,
            client.ComputerName, client.ClientVersion, client.ApprovalState, isOnline, client.LastIp,
            client.LastSeenAt, client.RegisteredAt, hasSuspectedDuplicates);
}

/// <summary>
/// 客户端详情。
/// </summary>
/// <param name="Client">基本信息。</param>
/// <param name="Info">客户端最近一次上报的信息。</param>
/// <param name="Capabilities">客户端最近一次上报的能力。</param>
/// <param name="EnrollmentCodeId">注册时使用的注册码 ID。</param>
/// <param name="SessionOpenedAt">当前会话的打开时间。离线时为 null。</param>
public record ClientDetailDto(
    ClientDto Client,
    ClientInfo? Info,
    IReadOnlyList<string> Capabilities,
    Guid? EnrollmentCodeId,
    DateTimeOffset? SessionOpenedAt);

/// <summary>
/// 客户端列表。
/// </summary>
/// <param name="Items">当前页的客户端。</param>
/// <param name="Total">符合条件的客户端总数。</param>
public record ClientPageDto(IReadOnlyList<ClientDto> Items, int Total);

/// <summary>
/// 客户端列表查询参数。
/// </summary>
/// <param name="OrgNodeId">只返回此节点中的客户端。</param>
/// <param name="IncludeDescendants">指定节点时是否包含后代节点，默认包含。</param>
/// <param name="Search">按显示名称、计算机名称、IP 模糊搜索，或按客户端 ID、CUID 精确搜索。</param>
/// <param name="ApprovalState">审批状态。</param>
/// <param name="Online">在线状态。</param>
/// <param name="Capability">只返回具有此能力的客户端。</param>
/// <param name="Offset">跳过的条数，默认 0。</param>
/// <param name="Limit">返回的最大条数，默认 50，最大 500。</param>
public record ClientListQuery(
    Guid? OrgNodeId,
    bool? IncludeDescendants,
    string? Search,
    ClientApprovalState? ApprovalState,
    bool? Online,
    string? Capability,
    int? Offset,
    int? Limit);

/// <summary>
/// 客户端能力。
/// </summary>
/// <param name="ClientId">客户端 ID。</param>
/// <param name="IsOnline">是否在线。离线客户端的能力为最近一次上报的值。</param>
/// <param name="Capabilities">能力。</param>
public record ClientCapabilitiesDto(Guid ClientId, bool IsOnline, IReadOnlyList<string> Capabilities);

/// <summary>
/// 修改客户端请求。
/// </summary>
/// <param name="DisplayName">显示名称，为空时清除。</param>
/// <param name="Note">备注，为空时清除。</param>
public record UpdateClientRequest(string? DisplayName, string? Note);

/// <summary>
/// 移动客户端请求。
/// </summary>
/// <param name="OrgNodeId">目标节点 ID。</param>
public record MoveClientRequest(Guid OrgNodeId);

/// <summary>
/// 合并客户端请求。
/// </summary>
/// <param name="SourceClientId">被合并的客户端（通常是重装前的旧记录）。合并后被删除。</param>
public record MergeClientRequest(Guid SourceClientId);

/// <summary>
/// 节点（含后代节点）中的客户端统计。
/// </summary>
/// <param name="Total">客户端总数。</param>
/// <param name="Approved">已批准的客户端数。</param>
/// <param name="Pending">等待审批的客户端数。</param>
/// <param name="Rejected">已拒绝的客户端数。</param>
/// <param name="Online">在线客户端数。</param>
/// <param name="Capabilities">每种能力在已批准的客户端中的覆盖数，用于批量操作前显示如“32/40 台支持截图”。</param>
public record ClientSummaryDto(
    int Total,
    int Approved,
    int Pending,
    int Rejected,
    int Online,
    IReadOnlyDictionary<string, int> Capabilities)
{
    internal static ClientSummaryDto From(ClientSummary summary) =>
        new(summary.Total, summary.Approved, summary.Pending, summary.Rejected, summary.Online, summary.Capabilities);
}
