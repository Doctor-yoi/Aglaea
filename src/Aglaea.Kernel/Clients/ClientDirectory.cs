using Aglaea.Kernel.Data;
using Aglaea.Kernel.Organization;
using Aglaea.PluginSdk.Clients;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Kernel.Clients;

/// <summary>
/// 查询客户端的只读实现，供功能插件使用。
/// </summary>
internal sealed class ClientDirectory(AglaeaDbContext db, ClientSessionTracker sessions) : IClientDirectory
{
    public async Task<ClientSnapshot?> GetAsync(Guid clientId, CancellationToken cancellationToken = default)
    {
        var client = await db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == clientId, cancellationToken);
        return client == null ? null : ToSnapshot(client);
    }

    public async Task<ClientSnapshot?> GetByCuidAsync(Guid cuid, CancellationToken cancellationToken = default)
    {
        var client = await db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Cuid == cuid, cancellationToken);
        return client == null ? null : ToSnapshot(client);
    }

    public async Task<IReadOnlyList<ClientSnapshot>> ListAsync(ClientSelector selector,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selector);
        var snapshots = await LoadAsync(selector.OrgNodeIds, selector.IncludeDescendants, selector.ApprovedOnly,
            cancellationToken);
        var required = selector.RequiredCapabilities ?? [];
        return snapshots
            .Where(s => selector.Online == null || s.IsOnline == selector.Online)
            .Where(s => required.All(r => ClientCapabilities.Satisfies(s.Capabilities, r)))
            .ToList();
    }

    public async Task<ClientTargets> ResolveTargetsAsync(IReadOnlyCollection<Guid> orgNodeIds,
        IReadOnlyCollection<string> requiredCapabilities, bool onlineOnly = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(requiredCapabilities);
        var snapshots = await LoadAsync(orgNodeIds, true, true, cancellationToken);
        var targets = new List<ClientSnapshot>();
        var skipped = new List<SkippedClient>();
        foreach (var snapshot in snapshots)
        {
            // 缺少能力比离线更需要管理员处理（例如升级客户端或下发插件），优先报告。
            var missing = ClientCapabilities.Missing(snapshot.Capabilities, requiredCapabilities);
            if (missing.Count > 0)
            {
                skipped.Add(new SkippedClient(snapshot, ClientSkipReason.MissingCapabilities, missing));
            }
            else if (onlineOnly && !snapshot.IsOnline)
            {
                skipped.Add(new SkippedClient(snapshot, ClientSkipReason.Offline, []));
            }
            else
            {
                targets.Add(snapshot);
            }
        }

        return new ClientTargets(targets, skipped);
    }

    private async Task<List<ClientSnapshot>> LoadAsync(IReadOnlyCollection<Guid> orgNodeIds, bool includeDescendants,
        bool approvedOnly, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(orgNodeIds);
        if (orgNodeIds.Count == 0)
        {
            return [];
        }

        var nodeIds = await OrgSubtree.ResolveAsync(db, null, orgNodeIds, includeDescendants, cancellationToken);
        var query = db.Clients.AsNoTracking().Where(c => nodeIds.Contains(c.OrgNodeId));
        if (approvedOnly)
        {
            query = query.Where(c => c.ApprovalState == ClientApprovalState.Approved);
        }

        var clients = await query.OrderBy(c => c.RegisteredAt).ThenBy(c => c.Id).ToListAsync(cancellationToken);
        return clients.Select(ToSnapshot).ToList();
    }

    private ClientSnapshot ToSnapshot(Client client)
    {
        var session = sessions.GetByCuid(client.Cuid);
        return new ClientSnapshot(client.Id, client.Cuid, client.BindingId, client.OrgNodeId, client.DisplayName,
            client.ComputerName, client.ApprovalState, session != null, session?.SessionId, client.Capabilities,
            client.Info, client.LastSeenAt);
    }
}
