using Aglaea.Plugins.ClassIsland.ClientPlugins.Data;

namespace Aglaea.Plugins.ClassIsland.ClientPlugins.Api;

/// <summary>
/// 可下发的客户端插件包。
/// </summary>
/// <param name="PluginId">客户端插件 ID。</param>
/// <param name="Name">名称。</param>
/// <param name="Version">版本。</param>
/// <param name="Description">描述。</param>
/// <param name="Size">包大小（字节）。</param>
/// <param name="Sha256">包的 SHA-256（十六进制小写）。</param>
/// <param name="MinClientVersion">要求的最低 ClassIsland 版本。</param>
/// <param name="SourcePluginId">内嵌该包的服务端插件 ID。</param>
/// <param name="SourcePluginName">内嵌该包的服务端插件名称。</param>
public sealed record ClientPluginPackageDto(
    string PluginId,
    string Name,
    string Version,
    string? Description,
    long Size,
    string Sha256,
    string? MinClientVersion,
    string SourcePluginId,
    string SourcePluginName);

/// <summary>
/// 分配。
/// </summary>
/// <param name="Id">ID。</param>
/// <param name="PluginId">客户端插件 ID。</param>
/// <param name="PluginName">客户端插件名称；插件包已不可用时为 null。</param>
/// <param name="TargetType">目标类型。</param>
/// <param name="TargetId">目标 ID。</param>
/// <param name="TargetName">目标名称。</param>
/// <param name="Inherited">按客户端查询时，是否继承自上级节点。</param>
/// <param name="CreatedAt">创建时间。</param>
public sealed record ClientPluginAssignmentDto(
    Guid Id,
    string PluginId,
    string? PluginName,
    ClientPluginTargetType TargetType,
    Guid TargetId,
    string? TargetName,
    bool Inherited,
    DateTimeOffset CreatedAt);

/// <summary>
/// 创建分配。
/// </summary>
/// <param name="PluginId">客户端插件 ID。</param>
/// <param name="TargetType">目标类型。</param>
/// <param name="TargetId">目标 ID：组织节点 ID 或客户端 ID。</param>
public sealed record CreateClientPluginAssignmentRequest(
    string PluginId,
    ClientPluginTargetType TargetType,
    Guid TargetId);

/// <summary>
/// 客户端插件在某个客户端上的安装状态。
/// </summary>
/// <param name="ClientId">客户端 ID。</param>
/// <param name="ClientName">客户端名称。</param>
/// <param name="IsOnline">客户端是否在线。</param>
/// <param name="PluginId">客户端插件 ID。</param>
/// <param name="Version">目标版本。</param>
/// <param name="State">状态。</param>
/// <param name="Message">说明。</param>
/// <param name="UpdatedAt">状态更新时间。</param>
public sealed record ClientPluginInstallationDto(
    Guid ClientId,
    string? ClientName,
    bool IsOnline,
    string PluginId,
    string Version,
    ClientPluginInstallState State,
    string? Message,
    DateTimeOffset UpdatedAt);
