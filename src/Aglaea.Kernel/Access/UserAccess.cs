namespace Aglaea.Kernel.Access;

/// <summary>
/// 用户的一项授权：在某个节点（及其子树）上拥有某个角色的权限。
/// </summary>
/// <param name="AssignmentId">授权 ID。</param>
/// <param name="RoleId">角色 ID。</param>
/// <param name="OrgNodeId">授予角色的节点 ID。</param>
/// <param name="NodePath">授予角色的节点路径。</param>
/// <param name="Permissions">角色的权限点。</param>
public record AccessGrant(Guid AssignmentId, Guid RoleId, Guid OrgNodeId, string NodePath,
    IReadOnlySet<string> Permissions)
{
    /// <summary>
    /// 判断此授权是否包含权限点。
    /// </summary>
    public bool Allows(string permission) =>
        Permissions.Contains(KernelPermissions.All) || Permissions.Contains(permission);

    /// <summary>
    /// 判断此授权是否覆盖路径为 <paramref name="nodePath"/> 的节点。
    /// </summary>
    public bool Covers(string nodePath) => nodePath.StartsWith(NodePath, StringComparison.Ordinal);
}

/// <summary>
/// 拥有某项权限的子树。
/// </summary>
/// <param name="OrgNodeId">子树根节点 ID。</param>
/// <param name="NodePath">子树根节点路径。</param>
public record PermittedSubtree(Guid OrgNodeId, string NodePath);

/// <summary>
/// 用户权限的快照，用于权限判断。
/// </summary>
public sealed class UserAccess(Guid userId, bool isRoot, IReadOnlyList<AccessGrant> grants)
{
    /// <summary>
    /// 没有任何权限的访问者。
    /// </summary>
    public static UserAccess None { get; } = new(Guid.Empty, false, []);

    public Guid UserId { get; } = userId;

    /// <summary>
    /// 是否为 root 用户。root 用户拥有全部权限。
    /// </summary>
    public bool IsRoot { get; } = isRoot;

    public IReadOnlyList<AccessGrant> Grants { get; } = grants;

    /// <summary>
    /// 判断是否在路径为 <paramref name="nodePath"/> 的节点上拥有权限。
    /// </summary>
    public bool Has(string permission, string nodePath) =>
        IsRoot || Grants.Any(g => g.Covers(nodePath) && g.Allows(permission));

    /// <summary>
    /// 判断是否在节点上拥有全部指定权限。通配权限只能由同样拥有通配权限的授权满足。
    /// </summary>
    public bool HasAll(IEnumerable<string> permissions, string nodePath) =>
        IsRoot || permissions.All(p => p == KernelPermissions.All
            ? Grants.Any(g => g.Covers(nodePath) && g.Permissions.Contains(KernelPermissions.All))
            : Has(p, nodePath));

    /// <summary>
    /// 判断节点是否在任一授权的子树中。
    /// </summary>
    public bool CanSee(string nodePath) => IsRoot || Grants.Any(g => g.Covers(nodePath));

    /// <summary>
    /// 获取拥有指定权限的子树根节点，已去掉被其它子树包含的节点。root 用户返回 <c>null</c>，表示整棵树。
    /// </summary>
    public IReadOnlyList<PermittedSubtree>? PermittedSubtrees(string permission)
    {
        if (IsRoot)
        {
            return null;
        }

        var grants = Grants.Where(g => g.Allows(permission)).DistinctBy(g => g.NodePath).ToList();
        return grants
            .Where(g => !grants.Any(other => other.NodePath != g.NodePath && other.Covers(g.NodePath)))
            .Select(g => new PermittedSubtree(g.OrgNodeId, g.NodePath))
            .ToList();
    }

    /// <summary>
    /// 判断是否可以在节点上授予或撤销包含指定权限的角色：需要在该节点上拥有授予角色的权限，且拥有角色的全部权限。
    /// </summary>
    public bool CanGrant(IEnumerable<string> rolePermissions, string nodePath) =>
        Has(KernelPermissions.RolesAssign, nodePath) && HasAll(rolePermissions, nodePath);

    /// <summary>
    /// 判断是否可以管理目标用户（停用、重置密码、删除等）：需要管理用户的全局权限，目标不是 root，
    /// 且目标的每一项授权都是自己可以授予的。这保证不能管理权限不低于自己的用户。
    /// </summary>
    public bool CanManage(UserAccess target, string rootPath)
    {
        if (target.IsRoot)
        {
            return false;
        }

        return IsRoot || (Has(KernelPermissions.UsersManage, rootPath)
                          && target.Grants.All(g => CanGrant(g.Permissions, g.NodePath)));
    }
}
