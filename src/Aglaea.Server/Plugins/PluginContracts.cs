using Aglaea.Kernel.Plugins;

namespace Aglaea.Server.Plugins;

/// <summary>
/// 等待重启后执行的插件操作。
/// </summary>
public enum PluginPendingAction
{
    /// <summary>
    /// 无。
    /// </summary>
    None,

    /// <summary>
    /// 安装新插件。
    /// </summary>
    Install,

    /// <summary>
    /// 更新为已上传的新版本。
    /// </summary>
    Update,

    /// <summary>
    /// 卸载（覆盖了内置插件的已安装版本卸载后恢复为内置版本）。
    /// </summary>
    Uninstall,

    /// <summary>
    /// 启用。
    /// </summary>
    Enable,

    /// <summary>
    /// 停用。
    /// </summary>
    Disable,
}

/// <summary>
/// 插件依赖。
/// </summary>
/// <param name="Id">依赖的插件 ID。</param>
/// <param name="IsRequired">是否为必需依赖。必需依赖不可用时插件加载失败。</param>
public record PluginDependencyDto(string Id, bool IsRequired);

/// <summary>
/// 插件注册的权限点。
/// </summary>
public record PluginPermissionDto(string Id, string Name, string Description);

/// <summary>
/// 服务端插件。
/// </summary>
/// <param name="Id">插件 ID。</param>
/// <param name="Name">名称。</param>
/// <param name="Description">描述。</param>
/// <param name="Version">当前运行的版本；尚未安装的插件为待安装的版本。</param>
/// <param name="Author">作者。</param>
/// <param name="ApiVersion">插件使用的 SDK 版本。</param>
/// <param name="Url">主页。</param>
/// <param name="IsBuiltin">是否为内置插件。内置插件不能卸载，只能停用。</param>
/// <param name="Status">当前运行状态。尚未安装的插件为 null。</param>
/// <param name="Error">加载失败的原因。</param>
/// <param name="IsEnabled">重启后是否启用。</param>
/// <param name="PendingAction">等待重启后执行的操作。</param>
/// <param name="PendingVersion">等待安装的版本。</param>
/// <param name="HasWeb">是否带有前端页面。</param>
/// <param name="ClientPackagePath">内嵌的客户端插件包路径，没有时为 null。</param>
/// <param name="MinClientVersion">内嵌的客户端插件要求的最低 ClassIsland 版本。</param>
/// <param name="Dependencies">依赖。</param>
/// <param name="RequiredBy">必需依赖此插件的其它插件。停用或卸载此插件会使它们加载失败。</param>
/// <param name="Permissions">注册的权限点。</param>
/// <param name="Capabilities">页面与操作依赖的客户端能力。</param>
public record PluginDto(
    string Id,
    string Name,
    string Description,
    string Version,
    string Author,
    string ApiVersion,
    string? Url,
    bool IsBuiltin,
    PluginStatus? Status,
    string? Error,
    bool IsEnabled,
    PluginPendingAction PendingAction,
    string? PendingVersion,
    bool HasWeb,
    string? ClientPackagePath,
    string? MinClientVersion,
    IReadOnlyList<PluginDependencyDto> Dependencies,
    IReadOnlyList<string> RequiredBy,
    IReadOnlyList<PluginPermissionDto> Permissions,
    IReadOnlyList<string> Capabilities);

/// <summary>
/// 插件列表。
/// </summary>
/// <param name="Items">插件。</param>
/// <param name="RestartRequired">是否有等待重启后生效的变更。</param>
public record PluginListDto(IReadOnlyList<PluginDto> Items, bool RestartRequired);

/// <summary>
/// 插件前端入口。
/// </summary>
/// <param name="Id">插件 ID。</param>
/// <param name="Name">插件名称。</param>
/// <param name="Version">插件版本。</param>
/// <param name="EntryUrl">前端入口模块的 URL。</param>
public record PluginWebEntryDto(string Id, string Name, string Version, string EntryUrl);
