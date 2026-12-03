using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Plugins;

namespace Aglaea.Kernel.Plugins;

/// <summary>
/// 插件状态。
/// </summary>
public enum PluginStatus
{
    /// <summary>
    /// 已加载。
    /// </summary>
    Loaded,

    /// <summary>
    /// 已停用。
    /// </summary>
    Disabled,

    /// <summary>
    /// 加载失败。
    /// </summary>
    Failed,
}

/// <summary>
/// 宿主发现的一个插件及其加载结果。
/// </summary>
public sealed class LoadedPlugin
{
    internal LoadedPlugin(PluginManifest manifest, string directory, bool isBuiltin)
    {
        Manifest = manifest;
        Directory = directory;
        IsBuiltin = isBuiltin;
    }

    /// <summary>
    /// 插件清单。
    /// </summary>
    public PluginManifest Manifest { get; }

    /// <summary>
    /// 插件目录。
    /// </summary>
    public string Directory { get; }

    /// <summary>
    /// 是否为内置插件。
    /// </summary>
    public bool IsBuiltin { get; }

    /// <summary>
    /// 插件状态。
    /// </summary>
    public PluginStatus Status { get; internal set; }

    /// <summary>
    /// 加载失败的原因。
    /// </summary>
    public string? Error { get; internal set; }

    /// <summary>
    /// 插件入口实例。仅在 <see cref="Status"/> 为 <see cref="PluginStatus.Loaded"/> 时有值。
    /// </summary>
    public AglaeaPlugin? Instance { get; internal set; }

    internal PluginLoadContext? LoadContext { get; set; }

    internal void Fail(string error)
    {
        Status = PluginStatus.Failed;
        Error = error;
        Instance = null;
    }
}
