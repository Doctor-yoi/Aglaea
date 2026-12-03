using Aglaea.Kernel.Organization;
using Aglaea.PluginSdk;

namespace Aglaea.Kernel.Access;

/// <summary>
/// 当前请求用户的权限检查。权限快照在一个请求（服务作用域）内只读取一次。
/// </summary>
public sealed class AccessControl(ICurrentUser currentUser, AccessService accessService) : IAccessControl
{
    private UserAccess? _access;

    public Guid? UserId => currentUser.UserId;

    /// <summary>
    /// 获取当前用户的权限快照。
    /// </summary>
    public async Task<UserAccess> GetAccessAsync(CancellationToken cancellationToken = default) =>
        _access ??= currentUser.UserId is { } id
            ? await accessService.GetAccessAsync(id, cancellationToken: cancellationToken)
            : UserAccess.None;

    public async Task<bool> HasPermissionAsync(string permission, Guid orgNodeId,
        CancellationToken cancellationToken = default)
    {
        var access = await GetAccessAsync(cancellationToken);
        return access.Has(permission, await accessService.GetNodePathAsync(orgNodeId, cancellationToken));
    }

    public async Task<bool> HasGlobalPermissionAsync(string permission, CancellationToken cancellationToken = default) =>
        (await GetAccessAsync(cancellationToken)).Has(permission, OrgNode.RootPath);

    public async Task EnsurePermissionAsync(string permission, Guid orgNodeId,
        CancellationToken cancellationToken = default)
    {
        if (!await HasPermissionAsync(permission, orgNodeId, cancellationToken))
        {
            throw AccessService.Denied();
        }
    }

    public async Task EnsureGlobalPermissionAsync(string permission, CancellationToken cancellationToken = default)
    {
        if (!await HasGlobalPermissionAsync(permission, cancellationToken))
        {
            throw AccessService.Denied();
        }
    }

    public async Task<IReadOnlyList<Guid>> GetPermittedSubtreesAsync(string permission,
        CancellationToken cancellationToken = default) =>
        (await GetAccessAsync(cancellationToken)).PermittedSubtrees(permission) is { } subtrees
            ? subtrees.Select(s => s.OrgNodeId).ToList()
            : [OrgNode.RootId];
}
