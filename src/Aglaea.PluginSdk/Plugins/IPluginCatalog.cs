namespace Aglaea.PluginSdk.Plugins;

/// <summary>
/// 当前已加载的一个服务端插件。
/// </summary>
/// <param name="Manifest">插件清单。</param>
/// <param name="Directory">插件文件所在目录（只读）。</param>
/// <param name="IsBuiltin">是否为内置插件。</param>
public sealed record LoadedPluginInfo(PluginManifest Manifest, string Directory, bool IsBuiltin);

/// <summary>
/// 查询当前已加载的服务端插件，例如用于读取插件内嵌的客户端插件包。
/// </summary>
public interface IPluginCatalog
{
    /// <summary>
    /// 获取当前已加载的插件。插件的安装、卸载与启停在服务器重启后生效，因此结果在运行期间不变。
    /// </summary>
    IReadOnlyList<LoadedPluginInfo> GetLoadedPlugins();
}
