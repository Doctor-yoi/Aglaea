namespace Aglaea.PluginSdk.Clients;

/// <summary>
/// 内置的客户端能力。功能插件只依赖能力，不关心客户端使用哪种绑定或哪个版本。
/// </summary>
/// <remarks>
/// 客户端插件提供的能力形如 <c>plugin:{插件 ID}@{版本}</c>，见 <see cref="Plugin"/>。
/// </remarks>
public static class ClientCapabilities
{
    /// <summary>
    /// 显示即时通知。
    /// </summary>
    public const string Notify = "notify";

    /// <summary>
    /// 重启客户端应用。
    /// </summary>
    public const string Restart = "restart";

    /// <summary>
    /// 接收组件配置下发。
    /// </summary>
    public const string ComponentsDelivery = "config.delivery.components";

    /// <summary>
    /// 拉取客户端日志。
    /// </summary>
    public const string PullLogs = "config.pull.logs";

    /// <summary>
    /// 安装服务器签名的客户端插件。
    /// </summary>
    public const string PluginInstall = "plugin.install";

    /// <summary>
    /// 与服务端插件通过通用消息通道通信。
    /// </summary>
    public const string PluginChannel = "plugin.channel";

    /// <summary>
    /// 远程截图（客户端本地开关默认关闭）。
    /// </summary>
    public const string Screenshot = "screenshot";

    /// <summary>
    /// 客户端插件提供的能力。
    /// </summary>
    public static string Plugin(string pluginId, string version) => $"plugin:{pluginId}@{version}";

    /// <summary>
    /// 判断能力集合是否满足所需能力。
    /// </summary>
    /// <remarks>
    /// 所需能力为不带版本的 <c>plugin:{插件 ID}</c> 时，客户端具有该插件的任意版本（<c>plugin:{插件 ID}@{版本}</c>）即满足；
    /// 其余能力按序数精确匹配。
    /// </remarks>
    public static bool Satisfies(IEnumerable<string> capabilities, string required)
    {
        if (required.StartsWith(PluginPrefix, StringComparison.Ordinal) && !required.Contains('@'))
        {
            var prefix = required + "@";
            return capabilities.Any(c => c == required || c.StartsWith(prefix, StringComparison.Ordinal));
        }

        return capabilities.Contains(required, StringComparer.Ordinal);
    }

    /// <summary>
    /// 返回能力集合缺少的所需能力。
    /// </summary>
    public static IReadOnlyList<string> Missing(IReadOnlyCollection<string> capabilities,
        IEnumerable<string> required) =>
        required.Where(r => !Satisfies(capabilities, r)).ToList();

    private const string PluginPrefix = "plugin:";
}
