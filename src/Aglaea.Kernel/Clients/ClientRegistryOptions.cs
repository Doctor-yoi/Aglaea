namespace Aglaea.Kernel.Clients;

/// <summary>
/// 客户端登记表配置，对应配置节 <c>Aglaea:Clients</c>。
/// </summary>
public sealed class ClientRegistryOptions
{
    /// <summary>
    /// 配置节名称。
    /// </summary>
    public const string SectionName = "Aglaea:Clients";

    /// <summary>
    /// 超过此时间没有心跳的会话视为离线。默认 2 分钟。
    /// </summary>
    public TimeSpan HeartbeatTimeout { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>
    /// 检查心跳超时的间隔。默认 15 秒。
    /// </summary>
    public TimeSpan SweepInterval { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>
    /// 将在线客户端的最近通信时间写入数据库的间隔。默认 1 分钟。
    /// </summary>
    public TimeSpan LastSeenFlushInterval { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// 是否允许不带注册码注册。不带注册码的客户端归入根节点。默认允许，以便不支持注册码的老版本客户端加入。
    /// </summary>
    public bool AllowRegistrationWithoutCode { get; set; } = true;

    /// <summary>
    /// 是否自动批准不带注册码注册的客户端。默认不批准，需要管理员审批。
    /// </summary>
    public bool AutoApproveWithoutCode { get; set; }
}
