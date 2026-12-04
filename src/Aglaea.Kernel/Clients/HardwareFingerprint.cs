using System.Security.Cryptography;
using System.Text;
using Aglaea.PluginSdk.Clients;

namespace Aglaea.Kernel.Clients;

/// <summary>
/// 根据客户端上报的机器序列号计算硬件指纹。
/// </summary>
/// <remarks>
/// 很多组装机和虚拟机的序列号是主板厂商留下的占位值（如 <c>To Be Filled By O.E.M.</c>），这些值不能区分电脑，计算结果为 <c>null</c>。
/// </remarks>
public static class HardwareFingerprint
{
    // 只包含字母和数字的占位值，比较前会去掉序列号中的标点。
    private static readonly HashSet<string> PlaceholderSerials = new(StringComparer.Ordinal)
    {
        "TOBEFILLEDBYOEM",
        "DEFAULTSTRING",
        "DEFAULT",
        "SYSTEMSERIALNUMBER",
        "SERIALNUMBER",
        "CHASSISSERIALNUMBER",
        "BASEBOARDSERIALNUMBER",
        "NONE",
        "NULL",
        "EMPTY",
        "OEM",
        "INVALID",
        "UNKNOWN",
        "NOTAPPLICABLE",
        "NOTSPECIFIED",
        "NOTAVAILABLE",
        "123456789",
        "1234567890",
        "0123456789",
    };

    /// <summary>
    /// 计算硬件指纹。序列号缺失或为占位值时返回 <c>null</c>。
    /// </summary>
    public static string? Compute(ClientInfo? info)
    {
        var serial = Normalize(info?.MachineSerial);
        if (serial == null)
        {
            return null;
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes("serial:" + serial));
        return Convert.ToHexStringLower(hash.AsSpan(0, 16));
    }

    /// <summary>
    /// 规范化序列号：去掉空白并转为大写。缺失或为占位值时返回 <c>null</c>。
    /// </summary>
    internal static string? Normalize(string? serial)
    {
        if (string.IsNullOrWhiteSpace(serial))
        {
            return null;
        }

        var normalized = new string(serial.Where(c => !char.IsWhiteSpace(c) && !char.IsControl(c)).ToArray())
            .ToUpperInvariant();
        var alphanumeric = new string(normalized.Where(char.IsAsciiLetterOrDigit).ToArray());
        if (alphanumeric.Length < 4 || PlaceholderSerials.Contains(alphanumeric) || alphanumeric.Distinct().Count() == 1)
        {
            return null;
        }

        return normalized;
    }
}
