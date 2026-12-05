using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Clients;

namespace Aglaea.Plugins.ClassIsland.Notifications;

/// <summary>
/// 集控通知插件的权限点。
/// </summary>
public static class NotificationPermissions
{
    /// <summary>
    /// 发送集控通知。
    /// </summary>
    public const string Send = "classisland.notifications.send";
}

/// <summary>
/// 检查当前用户能否向一组目标发送通知。
/// </summary>
internal sealed class NotificationAccess(IAccessControl access, IClientDirectory clients)
{
    private readonly Dictionary<Guid, bool> _nodes = [];
    private readonly Dictionary<Guid, Guid?> _clientNodes = [];

    /// <summary>
    /// 当前用户能否向所有目标发送通知。已删除的客户端只有能向根节点发送的用户才视为可以。
    /// </summary>
    public async Task<bool> CanSendAsync(IEnumerable<Guid> orgNodeIds, IEnumerable<Guid> clientIds,
        CancellationToken cancellationToken)
    {
        foreach (var nodeId in orgNodeIds)
        {
            if (!await CanSendToNodeAsync(nodeId, cancellationToken))
            {
                return false;
            }
        }

        foreach (var clientId in clientIds)
        {
            if (!_clientNodes.TryGetValue(clientId, out var nodeId))
            {
                nodeId = (await clients.GetAsync(clientId, cancellationToken))?.OrgNodeId;
                _clientNodes[clientId] = nodeId;
            }

            var allowed = nodeId is { } id
                ? await CanSendToNodeAsync(id, cancellationToken)
                : await access.HasGlobalPermissionAsync(NotificationPermissions.Send, cancellationToken);
            if (!allowed)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 确保当前用户能向所有目标发送通知。
    /// </summary>
    public async Task EnsureCanSendAsync(IEnumerable<Guid> orgNodeIds, IEnumerable<Guid> clientIds,
        CancellationToken cancellationToken)
    {
        if (!await CanSendAsync(orgNodeIds, clientIds, cancellationToken))
        {
            throw new DomainException(DomainErrorKind.Forbidden, "access_denied", "没有向所选对象发送通知的权限。");
        }
    }

    /// <summary>
    /// 确保当前用户至少能向某个节点发送通知。
    /// </summary>
    public async Task EnsureCanSendAnyAsync(CancellationToken cancellationToken)
    {
        if ((await access.GetPermittedSubtreesAsync(NotificationPermissions.Send, cancellationToken)).Count == 0)
        {
            throw new DomainException(DomainErrorKind.Forbidden, "access_denied", "没有发送集控通知的权限。");
        }
    }

    private async Task<bool> CanSendToNodeAsync(Guid nodeId, CancellationToken cancellationToken)
    {
        if (!_nodes.TryGetValue(nodeId, out var allowed))
        {
            allowed = await access.HasPermissionAsync(NotificationPermissions.Send, nodeId, cancellationToken);
            _nodes[nodeId] = allowed;
        }

        return allowed;
    }
}
