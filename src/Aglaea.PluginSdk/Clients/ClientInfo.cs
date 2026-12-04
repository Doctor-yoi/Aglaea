namespace Aglaea.PluginSdk.Clients;

/// <summary>
/// 客户端上报的基础信息。所有字段都是可选的，不同绑定和客户端版本能提供的信息不同。
/// </summary>
public sealed record ClientInfo
{
    /// <summary>
    /// 客户端版本，如 <c>2.0.0.0</c>。
    /// </summary>
    public string? ClientVersion { get; init; }

    /// <summary>
    /// 计算机名称。
    /// </summary>
    public string? ComputerName { get; init; }

    /// <summary>
    /// 操作系统描述，如 <c>Microsoft Windows 10.0.19045</c>。
    /// </summary>
    public string? OsDescription { get; init; }

    /// <summary>
    /// 操作系统架构，如 <c>X64</c>、<c>Arm64</c>。
    /// </summary>
    public string? Architecture { get; init; }

    /// <summary>
    /// 客户端运行时，如 <c>.NET 8.0.11</c>。
    /// </summary>
    public string? Runtime { get; init; }

    /// <summary>
    /// 系统启动时间。
    /// </summary>
    public DateTimeOffset? BootTime { get; init; }

    /// <summary>
    /// 客户端启动时间。
    /// </summary>
    public DateTimeOffset? ClientStartTime { get; init; }

    /// <summary>
    /// 处理器型号。
    /// </summary>
    public string? Cpu { get; init; }

    /// <summary>
    /// 物理内存总量（字节）。
    /// </summary>
    public long? MemoryBytes { get; init; }

    /// <summary>
    /// 机器序列号。内核据此计算硬件指纹，用于识别重装后的同一台电脑。
    /// </summary>
    public string? MachineSerial { get; init; }

    /// <summary>
    /// 网卡。
    /// </summary>
    public IReadOnlyList<NetworkInterfaceInfo> NetworkInterfaces { get; init; } = [];

    /// <summary>
    /// 显示器。
    /// </summary>
    public IReadOnlyList<DisplayInfo> Displays { get; init; } = [];
}

/// <summary>
/// 网卡信息。
/// </summary>
/// <param name="Name">网卡名称。</param>
/// <param name="MacAddress">MAC 地址。</param>
/// <param name="IpAddresses">本地 IP 地址。</param>
public sealed record NetworkInterfaceInfo(string Name, string? MacAddress, IReadOnlyList<string> IpAddresses);

/// <summary>
/// 显示器信息。
/// </summary>
/// <param name="Name">显示器名称。</param>
/// <param name="Width">水平分辨率（像素）。</param>
/// <param name="Height">垂直分辨率（像素）。</param>
/// <param name="Scale">缩放比例，如 1.5。</param>
/// <param name="IsPrimary">是否为主显示器。</param>
public sealed record DisplayInfo(string? Name, int Width, int Height, double? Scale, bool IsPrimary);
