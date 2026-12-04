using System.Text.Json;

namespace Aglaea.Plugins.ClassIsland.Core;

/// <summary>
/// 与 ClassIsland 客户端交换数据时使用的 JSON 选项。
/// </summary>
/// <remarks>
/// 与 ClassIsland 保存配置的格式一致：属性名为 PascalCase，枚举为数字。不能使用宿主 API 的 JSON 选项（枚举为字符串）。
/// </remarks>
public static class ClassIslandJson
{
    /// <summary>
    /// JSON 选项。
    /// </summary>
    public static JsonSerializerOptions Options { get; } = new();
}
