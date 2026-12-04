namespace Aglaea.Plugins.ClassIsland.Core.Api;

/// <summary>
/// 核心插件注册的权限点（与 manifest.yml 一致）。
/// </summary>
public static class CorePermissions
{
    /// <summary>
    /// 查看节点或客户端的集控配置。
    /// </summary>
    public const string ConfigRead = "classisland.config.read";

    /// <summary>
    /// 在节点或客户端上分配集控配置；在根节点上拥有时可以编辑配置对象。
    /// </summary>
    public const string ConfigWrite = "classisland.config.write";

    /// <summary>
    /// 修改集控设置（全局）。
    /// </summary>
    public const string SettingsManage = "classisland.settings.manage";
}
