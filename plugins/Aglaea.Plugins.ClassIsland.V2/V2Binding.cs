using Aglaea.PluginSdk.Clients;

namespace Aglaea.Plugins.ClassIsland.V2;

/// <summary>
/// v2 协议绑定的常量。
/// </summary>
public static class V2Binding
{
    /// <summary>
    /// 绑定 ID。
    /// </summary>
    public const string BindingId = "classisland-v2";

    /// <summary>
    /// 协议名称（gRPC 元数据 protocol_name），是 v2 客户端发送的固定值。
    /// </summary>
    public const string ProtocolName = "Cyrene_MSP";

    /// <summary>
    /// v2 客户端不上报能力，按协议推断的固定能力集合。
    /// </summary>
    public static IReadOnlyList<string> Capabilities { get; } =
    [
        ClientCapabilities.Notify,
        ClientCapabilities.Restart,
        ClientCapabilities.ComponentsDelivery,
        ClientCapabilities.PullLogs,
        "config.delivery.profile",
        "config.delivery.policy",
        "config.delivery.credential",
        "config.delivery.settings",
        "config.pull.appsettings",
        "config.pull.profile",
        "config.pull.components",
        "config.pull.automation",
        "config.pull.pluginlist",
        "audit",
    ];
}
