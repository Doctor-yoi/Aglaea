namespace Aglaea.Plugins.ClassIsland.ClientPlugins.Data;

/// <summary>
/// 分配目标的类型。
/// </summary>
public enum ClientPluginTargetType
{
    /// <summary>
    /// 组织节点，对节点下（含子节点）的全部客户端生效。
    /// </summary>
    OrgNode,

    /// <summary>
    /// 单个客户端。
    /// </summary>
    Client,
}

/// <summary>
/// 把客户端插件分配给节点或客户端：目标下的客户端应安装该插件的当前版本。
/// </summary>
public sealed class ClientPluginAssignment
{
    /// <summary>
    /// 插件 ID 的最大长度。
    /// </summary>
    public const int MaxPluginIdLength = 128;

    /// <summary>
    /// ID。
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// 客户端插件 ID。
    /// </summary>
    public string PluginId { get; set; } = "";

    /// <summary>
    /// 目标类型。
    /// </summary>
    public ClientPluginTargetType TargetType { get; set; }

    /// <summary>
    /// 目标 ID：组织节点 ID 或客户端 ID。
    /// </summary>
    public Guid TargetId { get; set; }

    /// <summary>
    /// 创建者。
    /// </summary>
    public Guid? CreatedBy { get; set; }

    /// <summary>
    /// 创建时间。
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// 客户端插件在某个客户端上的安装状态。
/// </summary>
public enum ClientPluginInstallState
{
    /// <summary>
    /// 客户端不支持安装（缺少能力、版本过低或协议不支持）。
    /// </summary>
    Unsupported,

    /// <summary>
    /// 已发送安装指令。
    /// </summary>
    Sent,

    /// <summary>
    /// 等待客户端本地确认。
    /// </summary>
    WaitingConfirmation,

    /// <summary>
    /// 已安装，等待客户端重启生效。
    /// </summary>
    PendingRestart,

    /// <summary>
    /// 已安装并生效。
    /// </summary>
    Installed,

    /// <summary>
    /// 客户端本地拒绝安装。
    /// </summary>
    Declined,

    /// <summary>
    /// 客户端校验插件包或签名失败。
    /// </summary>
    VerificationFailed,

    /// <summary>
    /// 安装失败。
    /// </summary>
    Failed,

    /// <summary>
    /// 已取消分配，正在卸载。
    /// </summary>
    Uninstalling,

    /// <summary>
    /// 曾经安装，之后被客户端本地卸载。不自动重装，管理员可以重新推送。
    /// </summary>
    RemovedByClient,
}

/// <summary>
/// 客户端插件在某个客户端上的安装记录。
/// </summary>
public sealed class ClientPluginInstallation
{
    /// <summary>
    /// 消息的最大长度。
    /// </summary>
    public const int MaxMessageLength = 512;

    /// <summary>
    /// 客户端 ID。
    /// </summary>
    public Guid ClientId { get; set; }

    /// <summary>
    /// 客户端插件 ID。
    /// </summary>
    public string PluginId { get; set; } = "";

    /// <summary>
    /// 目标版本。
    /// </summary>
    public string Version { get; set; } = "";

    /// <summary>
    /// 状态。
    /// </summary>
    public ClientPluginInstallState State { get; set; }

    /// <summary>
    /// 最近一次指令的请求 ID。
    /// </summary>
    public string? RequestId { get; set; }

    /// <summary>
    /// 客户端或服务器给出的说明。
    /// </summary>
    public string? Message { get; set; }

    /// <summary>
    /// 状态更新时间。
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; }
}
