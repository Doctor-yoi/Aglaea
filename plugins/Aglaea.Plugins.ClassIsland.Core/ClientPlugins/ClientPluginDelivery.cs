namespace Aglaea.Plugins.ClassIsland.Core.ClientPlugins;

/// <summary>
/// 一个可以下发给客户端的 ClassIsland 客户端插件包。
/// </summary>
/// <param name="PluginId">客户端插件 ID。</param>
/// <param name="Version">客户端插件版本。</param>
/// <param name="Name">客户端插件名称。</param>
/// <param name="Size">插件包大小（字节）。</param>
/// <param name="Sha256">插件包的 SHA-256。</param>
/// <param name="MinClientVersion">需要的最低 ClassIsland 版本，没有要求时为 null。</param>
public sealed record ClientPluginPackage(
    string PluginId,
    string Version,
    string Name,
    long Size,
    byte[] Sha256,
    string? MinClientVersion);

/// <summary>
/// 客户端插件包的来源，由客户端插件下发插件实现，供绑定插件提供下载。
/// </summary>
public interface IClientPluginPackageSource
{
    /// <summary>
    /// 查找插件包。
    /// </summary>
    ClientPluginPackage? Find(string pluginId, string version);

    /// <summary>
    /// 打开插件包内容。找不到时返回 null。
    /// </summary>
    Stream? OpenRead(string pluginId, string version);
}

/// <summary>
/// 安装或卸载客户端插件的指令。
/// </summary>
/// <param name="RequestId">请求 ID，客户端回复结果时带回。</param>
/// <param name="Package">要安装的插件包。卸载时为 null。</param>
/// <param name="PluginId">插件 ID。</param>
public sealed record ClientPluginOperation(string RequestId, string PluginId, ClientPluginPackage? Package);

/// <summary>
/// 向在线客户端下发客户端插件，由支持插件安装的客户端绑定（v3）实现。
/// </summary>
public interface IClientPluginDelivery
{
    /// <summary>
    /// 绑定 ID。
    /// </summary>
    string BindingId { get; }

    /// <summary>
    /// 发送安装或卸载指令。安装指令由绑定负责签名并提供下载地址。
    /// </summary>
    /// <returns>是否已放入客户端的发送队列。客户端不在线时返回 false。</returns>
    ValueTask<bool> SendAsync(Guid cuid, ClientPluginOperation operation, CancellationToken cancellationToken = default);
}

/// <summary>
/// 客户端回复的插件操作状态。
/// </summary>
public enum ClientPluginOperationStatus
{
    /// <summary>
    /// 已发送，等待客户端回复。
    /// </summary>
    Sent,

    /// <summary>
    /// 等待本机用户确认。
    /// </summary>
    WaitingConfirmation,

    /// <summary>
    /// 已安装或卸载，客户端重启后生效。
    /// </summary>
    PendingRestart,

    /// <summary>
    /// 客户端已经是目标状态。
    /// </summary>
    AlreadyDone,

    /// <summary>
    /// 本机用户拒绝。
    /// </summary>
    Declined,

    /// <summary>
    /// 签名或校验和不符。
    /// </summary>
    VerificationFailed,

    /// <summary>
    /// 失败。
    /// </summary>
    Failed,
}

/// <summary>
/// 客户端回复的插件操作结果。
/// </summary>
public sealed record ClientPluginOperationResult(
    string RequestId,
    string PluginId,
    string? Version,
    ClientPluginOperationStatus Status,
    string? Message);

/// <summary>
/// 接收客户端回复的插件操作结果，由客户端插件下发插件实现。
/// </summary>
public interface IClientPluginResultSink
{
    /// <summary>
    /// 处理结果。
    /// </summary>
    Task OnResultAsync(Guid cuid, ClientPluginOperationResult result, CancellationToken cancellationToken);
}
