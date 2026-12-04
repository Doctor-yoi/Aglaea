namespace Aglaea.Kernel.Plugins;

/// <summary>
/// 标记端点由哪个插件映射。
/// </summary>
/// <param name="PluginId">插件 ID。</param>
public sealed record PluginEndpointMetadata(string PluginId);
