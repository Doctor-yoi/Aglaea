using Aglaea.PluginSdk.Clients;

namespace Aglaea.Kernel.Clients;

/// <summary>
/// 登记表中的客户端。
/// </summary>
public class Client
{
    public const int MaxBindingIdLength = 64;
    public const int MaxDisplayNameLength = 64;
    public const int MaxNoteLength = 200;

    /// <summary>
    /// 客户端在 Aglaea 中的 ID。
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// 客户端唯一 ID，由客户端生成并在注册时上报。
    /// </summary>
    public Guid Cuid { get; set; }

    /// <summary>
    /// 客户端最近一次使用的绑定 ID，如 <c>classisland-v2</c>。
    /// </summary>
    public string BindingId { get; set; } = "";

    /// <summary>
    /// 所属节点 ID。
    /// </summary>
    public Guid OrgNodeId { get; set; }

    /// <summary>
    /// 管理员设置的显示名称。
    /// </summary>
    public string? DisplayName { get; set; }

    /// <summary>
    /// 管理员备注。
    /// </summary>
    public string? Note { get; set; }

    /// <summary>
    /// 审批状态。
    /// </summary>
    public ClientApprovalState ApprovalState { get; set; }

    /// <summary>
    /// 注册时使用的注册码 ID。
    /// </summary>
    public Guid? EnrollmentCodeId { get; set; }

    /// <summary>
    /// 注册时间。
    /// </summary>
    public DateTimeOffset RegisteredAt { get; set; }

    /// <summary>
    /// 最近一次与服务器通信的时间。在线期间由内核定期刷新。
    /// </summary>
    public DateTimeOffset? LastSeenAt { get; set; }

    /// <summary>
    /// 最近一次连接的 IP。
    /// </summary>
    public string? LastIp { get; set; }

    /// <summary>
    /// 客户端版本，取自 <see cref="Info"/>，单独存储以便查询。
    /// </summary>
    public string? ClientVersion { get; set; }

    /// <summary>
    /// 计算机名称，取自 <see cref="Info"/>，单独存储以便查询。
    /// </summary>
    public string? ComputerName { get; set; }

    /// <summary>
    /// 硬件指纹，见 <see cref="Clients.HardwareFingerprint"/>。硬件指纹相同而 CUID 不同的客户端疑似为重装后的同一台电脑。
    /// </summary>
    public string? HardwareFingerprint { get; set; }

    /// <summary>
    /// 客户端最近一次上报的信息。
    /// </summary>
    public ClientInfo? Info { get; set; }

    /// <summary>
    /// 客户端最近一次上报的能力，按序数排序且不重复。
    /// </summary>
    public List<string> Capabilities { get; set; } = [];
}
