namespace Aglaea.Kernel.Plugins;

/// <summary>
/// 插件键值存储中的一项。
/// </summary>
public sealed class PluginData
{
    /// <summary>
    /// 插件 ID。
    /// </summary>
    public required string PluginId { get; set; }

    /// <summary>
    /// 键。
    /// </summary>
    public required string Key { get; set; }

    /// <summary>
    /// JSON 值。
    /// </summary>
    public required string Value { get; set; }

    /// <summary>
    /// 最后修改时间。
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; }
}
