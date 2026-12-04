using Aglaea.Kernel.Data;
using Aglaea.PluginSdk.Realtime;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Server.Realtime;

/// <summary>
/// 实时事件。
/// </summary>
/// <param name="Type">事件类型，如 <c>clients.online</c>。</param>
/// <param name="Data">事件数据。</param>
public record RealtimeEvent(string Type, object? Data);

/// <summary>
/// 按权限范围向已连接的 Web 用户推送事件。
/// </summary>
internal sealed partial class RealtimeNotifier(
    IHubContext<RealtimeHub> hub,
    RealtimeConnections connections,
    IServiceScopeFactory scopeFactory,
    ILogger<RealtimeNotifier> logger) : IRealtimeNotifier
{
    public async Task PublishAsync(string type, IReadOnlyCollection<Guid> orgNodeIds, string permission,
        object? data, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);
        var all = connections.GetAll();
        if (all.Count == 0 || orgNodeIds.Count == 0)
        {
            return;
        }

        var paths = await GetNodePathsAsync(orgNodeIds, cancellationToken);
        var targets = all
            .Where(c => paths.Any(p => c.Access.Has(permission, p)))
            .Select(c => c.ConnectionId)
            .ToList();
        if (targets.Count == 0)
        {
            return;
        }

        try
        {
            await hub.Clients.Clients(targets)
                .SendAsync(RealtimeHub.EventMethod, new RealtimeEvent(type, data), cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogSendFailed(e, type);
        }
    }

    private async Task<List<string>> GetNodePathsAsync(IReadOnlyCollection<Guid> orgNodeIds,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AglaeaDbContext>();
        var ids = orgNodeIds.Distinct().ToList();
        return await db.OrgNodes.AsNoTracking()
            .Where(n => ids.Contains(n.Id))
            .Select(n => n.Path)
            .ToListAsync(cancellationToken);
    }

    [LoggerMessage(LogLevel.Warning, "推送实时事件 {Type} 失败。")]
    private partial void LogSendFailed(Exception exception, string type);
}
