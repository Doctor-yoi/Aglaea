using Aglaea.Plugins.ClassIsland.V3.Protocol;
using Aglaea.PluginSdk.Clients;
using SdkClientInfo = Aglaea.PluginSdk.Clients.ClientInfo;

namespace Aglaea.Plugins.ClassIsland.V3;

/// <summary>
/// v3 协议绑定的常量与转换。
/// </summary>
public static class V3Binding
{
    /// <summary>
    /// 绑定 ID。
    /// </summary>
    public const string BindingId = "classisland-v3";

    /// <summary>
    /// 协议版本。
    /// </summary>
    public const int ProtocolVersion = 3;

    /// <summary>
    /// 客户端心跳间隔。
    /// </summary>
    public const int HeartbeatIntervalSeconds = 10;

    /// <summary>
    /// HTTP 拉取的路径前缀。
    /// </summary>
    public const string HttpPrefix = "/api/v3/client";

    /// <summary>
    /// 客户端插件包的下载路径。
    /// </summary>
    public static string PluginDownloadPath(string pluginId, string version) =>
        $"{HttpPrefix}/plugins/{Uri.EscapeDataString(pluginId)}/{Uri.EscapeDataString(version)}";

    private const int MaxText = 256;
    private const int MaxItems = 64;

    /// <summary>
    /// 把协议中的客户端信息转换为内核的客户端信息，截断过长的字段。
    /// </summary>
    public static SdkClientInfo? ToSdk(Protocol.ClientInfo? info)
    {
        if (info == null)
        {
            return null;
        }

        return new SdkClientInfo
        {
            ClientVersion = Text(info.ClientVersion),
            ComputerName = Text(info.ComputerName),
            OsDescription = Text(info.OsDescription),
            Architecture = Text(info.Architecture),
            Runtime = Text(info.Runtime),
            BootTime = info.BootTime?.ToDateTimeOffset(),
            ClientStartTime = info.ClientStartTime?.ToDateTimeOffset(),
            Cpu = Text(info.Cpu),
            MemoryBytes = info.MemoryBytes > 0 ? info.MemoryBytes : null,
            MachineSerial = Text(info.MachineSerial),
            NetworkInterfaces = info.NetworkInterfaces.Take(MaxItems)
                .Select(n => new NetworkInterfaceInfo(Text(n.Name) ?? "", Text(n.MacAddress)?.ToUpperInvariant(),
                    n.IpAddresses.Take(MaxItems).Select(ip => Text(ip)!).Where(ip => ip != null).ToList()))
                .ToList(),
            Displays = info.Displays.Take(MaxItems)
                .Select(d => new DisplayInfo(Text(d.Name), d.Width, d.Height, d.Scale > 0 ? d.Scale : null, d.IsPrimary))
                .ToList(),
        };
    }

    private static string? Text(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        value = value.Trim();
        return value.Length > MaxText ? value[..MaxText] : value;
    }
}
