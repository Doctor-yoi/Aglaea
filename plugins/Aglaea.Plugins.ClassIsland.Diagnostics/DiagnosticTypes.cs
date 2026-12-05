using Aglaea.PluginSdk.Clients;
using ClassIsland.Shared.Protobuf.Enum;

namespace Aglaea.Plugins.ClassIsland.Diagnostics;

/// <summary>
/// 可以拉取的配置类型及其需要的客户端能力。
/// </summary>
internal static class DiagnosticTypes
{
    /// <summary>
    /// 类型 → 需要的能力。
    /// </summary>
    public static IReadOnlyDictionary<ConfigTypes, string> Capabilities { get; } = new Dictionary<ConfigTypes, string>
    {
        [ConfigTypes.AppSettings] = "config.pull.appsettings",
        [ConfigTypes.Profile] = "config.pull.profile",
        [ConfigTypes.CurrentComponent] = "config.pull.components",
        [ConfigTypes.CurrentAutomation] = "config.pull.automation",
        [ConfigTypes.Logs] = ClientCapabilities.PullLogs,
        [ConfigTypes.PluginList] = "config.pull.pluginlist",
    };

    /// <summary>
    /// 解析类型名称，不支持的类型返回 null。
    /// </summary>
    public static ConfigTypes? Parse(string name) =>
        Enum.TryParse<ConfigTypes>(name, out var type) && Capabilities.ContainsKey(type) ? type : null;
}
