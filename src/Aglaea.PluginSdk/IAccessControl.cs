namespace Aglaea.PluginSdk;

/// <summary>
/// 当前请求用户的权限检查。
/// </summary>
/// <remarks>
/// 角色在组织树节点上授予，对该节点的整个子树生效。root 用户拥有全部权限。
/// 全局权限指在组织树根节点上拥有的权限。
/// </remarks>
public interface IAccessControl
{
    /// <summary>
    /// 当前用户 ID。未登录时为 <c>null</c>。
    /// </summary>
    Guid? UserId { get; }

    /// <summary>
    /// 判断当前用户是否在指定节点上拥有权限。
    /// </summary>
    /// <exception cref="DomainException">节点不存在。</exception>
    Task<bool> HasPermissionAsync(string permission, Guid orgNodeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 判断当前用户是否拥有全局权限。
    /// </summary>
    Task<bool> HasGlobalPermissionAsync(string permission, CancellationToken cancellationToken = default);

    /// <summary>
    /// 确保当前用户在指定节点上拥有权限。
    /// </summary>
    /// <exception cref="DomainException">节点不存在，或当前用户没有权限。</exception>
    Task EnsurePermissionAsync(string permission, Guid orgNodeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 确保当前用户拥有全局权限。
    /// </summary>
    /// <exception cref="DomainException">当前用户没有权限。</exception>
    Task EnsureGlobalPermissionAsync(string permission, CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取当前用户拥有指定权限的子树根节点 ID。用于按权限过滤列表：结果中节点及其后代上的对象均可访问。
    /// </summary>
    Task<IReadOnlyList<Guid>> GetPermittedSubtreesAsync(string permission, CancellationToken cancellationToken = default);
}
