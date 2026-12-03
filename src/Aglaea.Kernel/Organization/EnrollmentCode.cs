namespace Aglaea.Kernel.Organization;

/// <summary>
/// 注册码。客户端使用注册码加入集控后归入对应的组织树节点。
/// </summary>
public class EnrollmentCode
{
    /// <summary>
    /// 注册码 ID。
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// 注册码，规范化后的形式（大写、无分隔符）。展示时使用 <see cref="EnrollmentCodeFormat.Format"/>。
    /// </summary>
    public string Code { get; set; } = "";

    /// <summary>
    /// 客户端加入后归入的节点 ID。
    /// </summary>
    public Guid OrgNodeId { get; set; }

    /// <summary>
    /// 客户端加入后归入的节点。
    /// </summary>
    public OrgNode OrgNode { get; set; } = null!;

    /// <summary>
    /// 备注。
    /// </summary>
    public string? Note { get; set; }

    /// <summary>
    /// 使用此注册码加入的客户端是否需要管理员审批。
    /// </summary>
    public bool RequiresApproval { get; set; }

    /// <summary>
    /// 过期时间。<c>null</c> 表示永不过期。
    /// </summary>
    public DateTimeOffset? ExpiresAt { get; set; }

    /// <summary>
    /// 最大使用次数。<c>null</c> 表示不限次数。
    /// </summary>
    public int? MaxUses { get; set; }

    /// <summary>
    /// 已使用次数。
    /// </summary>
    public int UsedCount { get; set; }

    /// <summary>
    /// 是否已作废。
    /// </summary>
    public bool IsRevoked { get; set; }

    /// <summary>
    /// 创建者的用户 ID。
    /// </summary>
    public Guid? CreatedByUserId { get; set; }

    /// <summary>
    /// 创建时间。
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// 判断注册码在指定时间是否可用。
    /// </summary>
    public bool IsUsableAt(DateTimeOffset time) =>
        !IsRevoked && (ExpiresAt == null || time < ExpiresAt) && (MaxUses == null || UsedCount < MaxUses);
}
