namespace Aglaea.Kernel.Plugins;

/// <summary>
/// 插件宿主的目录配置。
/// </summary>
public sealed class PluginHostOptions
{
    /// <summary>
    /// 内置插件目录。其中每个子目录是一个已解压的插件。
    /// </summary>
    public required string BuiltinPluginsPath { get; init; }

    /// <summary>
    /// 插件数据根目录。已安装的插件、待安装的插件包、插件状态和插件数据都存放在此目录下。
    /// </summary>
    public required string PluginsDataPath { get; init; }

    internal string InstalledPath => Path.Combine(PluginsDataPath, "installed");
    internal string PendingPath => Path.Combine(PluginsDataPath, "pending");
    internal string PluginDataRoot => Path.Combine(PluginsDataPath, "data");
    internal string StateFilePath => Path.Combine(PluginsDataPath, "state.json");
}
