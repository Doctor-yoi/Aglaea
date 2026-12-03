using Aglaea.Kernel.Organization;

namespace Aglaea.Server.Organization;

/// <summary>
/// 组织树节点。
/// </summary>
/// <param name="Id">节点 ID。</param>
/// <param name="ParentId">父节点 ID。根节点为 null。</param>
/// <param name="Name">节点名称。</param>
/// <param name="Kind">节点类型：root、school、grade、class、group 或自定义类型。</param>
/// <param name="SortOrder">同级排序，升序。</param>
/// <param name="Depth">深度，根节点为 0。</param>
/// <param name="Accessible">当前用户是否在此节点上拥有授权。为 false 时只是为了显示路径而返回的祖先节点。</param>
public record OrgNodeDto(Guid Id, Guid? ParentId, string Name, string Kind, int SortOrder, int Depth,
    bool Accessible)
{
    internal static OrgNodeDto From(OrgNode node, bool accessible = true) =>
        new(node.Id, node.ParentId, node.Name, node.Kind, node.SortOrder, node.Depth, accessible);
}

/// <summary>
/// 创建节点请求。
/// </summary>
public record CreateOrgNodeRequest(Guid ParentId, string Name, string Kind, int SortOrder = 0);

/// <summary>
/// 修改节点请求。
/// </summary>
public record UpdateOrgNodeRequest(string Name, string Kind, int SortOrder);

/// <summary>
/// 移动节点请求。
/// </summary>
/// <param name="ParentId">新的父节点 ID。</param>
public record MoveOrgNodeRequest(Guid ParentId);

/// <summary>
/// 注册码。
/// </summary>
/// <param name="Code">注册码，格式为 XXXX-XXXX。</param>
/// <param name="IsUsable">当前是否可用（未作废、未过期、未用完）。</param>
public record EnrollmentCodeDto(
    Guid Id,
    string Code,
    Guid OrgNodeId,
    string? Note,
    bool RequiresApproval,
    DateTimeOffset? ExpiresAt,
    int? MaxUses,
    int UsedCount,
    bool IsRevoked,
    bool IsUsable,
    DateTimeOffset CreatedAt)
{
    internal static EnrollmentCodeDto From(EnrollmentCode code, DateTimeOffset now) =>
        new(code.Id, EnrollmentCodeFormat.Format(code.Code), code.OrgNodeId, code.Note, code.RequiresApproval,
            code.ExpiresAt, code.MaxUses, code.UsedCount, code.IsRevoked, code.IsUsableAt(now), code.CreatedAt);
}

/// <summary>
/// 创建注册码请求。
/// </summary>
/// <param name="RequiresApproval">使用此注册码加入的客户端是否需要审批。</param>
/// <param name="ExpiresAt">过期时间，为空表示永不过期。</param>
/// <param name="MaxUses">最大使用次数，为空表示不限。</param>
/// <param name="Note">备注。</param>
public record CreateEnrollmentCodeRequest(bool RequiresApproval, DateTimeOffset? ExpiresAt = null,
    int? MaxUses = null, string? Note = null);
