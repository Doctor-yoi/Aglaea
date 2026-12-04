namespace Aglaea.Kernel.Access;

/// <summary>
/// 权限点信息。
/// </summary>
/// <param name="Id">权限点 ID。</param>
/// <param name="Name">权限点名称。</param>
/// <param name="Description">权限点描述。</param>
/// <param name="IsGlobal">是否只在全局（组织树根节点）上有意义，如管理用户、管理插件。</param>
/// <param name="Source">来源：<c>kernel</c> 或插件 ID。</param>
public record PermissionInfo(string Id, string Name, string Description, bool IsGlobal, string Source);

/// <summary>
/// 一组权限点的来源。内核和每个已加载的插件各注册一个。
/// </summary>
/// <param name="SourceId">来源 ID：<c>kernel</c> 或插件 ID。</param>
/// <param name="Permissions">权限点。</param>
public record PermissionSource(string SourceId, IReadOnlyList<PermissionInfo> Permissions);

/// <summary>
/// 内核定义的权限点。
/// </summary>
public static class KernelPermissions
{
    /// <summary>
    /// 通配权限，表示拥有全部权限（包括插件新增的权限）。只用于内置的管理员角色。
    /// </summary>
    public const string All = "*";

    public const string OrgManage = "org.manage";
    public const string EnrollmentManage = "enrollment.manage";
    public const string RolesAssign = "roles.assign";
    public const string RolesManage = "roles.manage";
    public const string UsersManage = "users.manage";
    public const string PluginsManage = "plugins.manage";
    public const string ClientsRead = "clients.read";
    public const string ClientsManage = "clients.manage";
    public const string LogsRead = "logs.read";

    internal const string SourceId = "kernel";

    internal static PermissionSource Source { get; } = new(SourceId,
    [
        new(OrgManage, "管理组织架构", "在节点下创建子节点，修改、移动、删除子树中的节点。", false, SourceId),
        new(EnrollmentManage, "管理注册码", "创建与作废客户端注册码。", false, SourceId),
        new(ClientsRead, "查看客户端", "查看子树中的客户端、在线状态与客户端信息。", false, SourceId),
        new(ClientsManage, "管理客户端", "审批、重命名、移动、合并、删除子树中的客户端。移动时需要在目标节点上也拥有此权限。", false, SourceId),
        new(RolesAssign, "授予角色", "在子树中为用户授予或撤销角色。只能授予自己在该节点上拥有全部权限的角色。", false, SourceId),
        new(RolesManage, "管理角色", "创建、修改、删除角色。", true, SourceId),
        new(UsersManage, "管理用户", "创建、停用用户，重置用户密码。", true, SourceId),
        new(PluginsManage, "管理插件", "安装、卸载、启用、停用服务端插件。", true, SourceId),
        new(LogsRead, "查看操作日志", "查看所有用户的管理操作记录。", true, SourceId),
    ]);
}
