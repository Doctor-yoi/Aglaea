namespace Aglaea.Plugins.ClassIsland.ClientPlugins;

/// <summary>
/// 客户端插件管理插件的权限点。
/// </summary>
public static class ClientPluginPermissions
{
    /// <summary>
    /// 查看可下发的客户端插件、分配情况与安装状态。
    /// </summary>
    public const string Read = "classisland.clientplugins.read";

    /// <summary>
    /// 分配、取消分配客户端插件，重新推送安装。
    /// </summary>
    public const string Manage = "classisland.clientplugins.manage";
}
