using Aglaea.Kernel.Access;
using Aglaea.PluginSdk.Clients;
using Aglaea.PluginSdk.Realtime;

namespace Aglaea.Server.Realtime;

/// <summary>
/// 客户端实时事件的数据。
/// </summary>
/// <param name="ClientId">客户端 ID。</param>
/// <param name="Cuid">客户端唯一 ID。</param>
/// <param name="OrgNodeId">客户端（事件发生后）所属的节点 ID。</param>
/// <param name="PreviousOrgNodeId">移动或合并前所属的节点 ID。</param>
/// <param name="MergedIntoClientId">合并的目标客户端 ID。</param>
public record ClientRealtimeEventData(
    Guid ClientId,
    Guid Cuid,
    Guid OrgNodeId,
    Guid? PreviousOrgNodeId,
    Guid? MergedIntoClientId);

/// <summary>
/// 将客户端事件推送给有权查看该客户端的 Web 用户。
/// </summary>
/// <remarks>
/// 事件类型为 <c>clients.</c> 加上首字母小写的 <see cref="ClientEventKind"/>，如 <c>clients.online</c>、
/// <c>clients.approvalChanged</c>。移动、合并事件同时推送给原节点的查看者，使其能从列表中移除该客户端。
/// </remarks>
internal sealed class ClientEventRealtimeForwarder(IRealtimeNotifier notifier) : IClientEventListener
{
    public const string TypePrefix = "clients.";

    public async ValueTask OnClientEventAsync(ClientEvent clientEvent, CancellationToken cancellationToken)
    {
        IReadOnlyCollection<Guid> nodes = clientEvent.PreviousOrgNodeId is { } previous
            ? [clientEvent.OrgNodeId, previous]
            : [clientEvent.OrgNodeId];
        await notifier.PublishAsync(TypeOf(clientEvent.Kind), nodes, KernelPermissions.ClientsRead,
            new ClientRealtimeEventData(clientEvent.ClientId, clientEvent.Cuid, clientEvent.OrgNodeId,
                clientEvent.PreviousOrgNodeId, clientEvent.MergedIntoClientId),
            cancellationToken);
    }

    internal static string TypeOf(ClientEventKind kind)
    {
        var name = kind.ToString();
        return TypePrefix + char.ToLowerInvariant(name[0]) + name[1..];
    }
}
