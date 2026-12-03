using Aglaea.PluginSdk.Plugins;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Aglaea.PluginSdk;

/// <summary>
/// 插件上下文，提供插件自身的信息与运行环境。
/// </summary>
public interface IPluginContext
{
    /// <summary>
    /// 插件清单。
    /// </summary>
    PluginManifest Manifest { get; }

    /// <summary>
    /// 插件文件所在目录。此目录只读，插件不应向其中写入数据。
    /// </summary>
    string PluginDirectory { get; }

    /// <summary>
    /// 插件的数据目录。插件需要持久化的文件应当存放在此目录中。
    /// </summary>
    string DataDirectory { get; }

    /// <summary>
    /// 插件配置，对应宿主配置中的 <c>Plugins:{插件 ID}</c> 节。
    /// </summary>
    IConfiguration Configuration { get; }

    /// <summary>
    /// 宿主环境。
    /// </summary>
    IHostEnvironment Environment { get; }

    /// <summary>
    /// 是否为随服务器发布的内置插件。
    /// </summary>
    bool IsBuiltin { get; }
}
