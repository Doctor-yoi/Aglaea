namespace Aglaea.PluginSdk;

/// <summary>
/// Aglaea PluginSdk 的版本信息。
/// </summary>
public static class SdkInfo
{
    /// <summary>
    /// 当前 SDK 的 API 版本。插件清单中的 <c>apiVersion</c> 主版本号必须与之相同，且不能高于此版本。
    /// </summary>
    public static Version ApiVersion { get; } = new(1, 0, 0);
}
