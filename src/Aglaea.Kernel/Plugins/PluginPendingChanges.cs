using Aglaea.PluginSdk.Plugins;

namespace Aglaea.Kernel.Plugins;

/// <summary>
/// 等待重启后生效的插件变更。
/// </summary>
/// <param name="Installs">已上传、等待安装的插件包（包括已有插件的新版本）。</param>
/// <param name="Uninstalls">等待卸载的插件 ID。</param>
/// <param name="Disabled">被设置为停用的插件 ID（重启后的期望状态）。</param>
public sealed record PluginPendingChanges(
    IReadOnlyList<PluginManifest> Installs,
    IReadOnlySet<string> Uninstalls,
    IReadOnlySet<string> Disabled);
