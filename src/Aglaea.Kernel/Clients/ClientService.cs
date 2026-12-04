using Aglaea.Kernel.Data;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Clients;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Kernel.Clients;

/// <summary>
/// 客户端查询条件。
/// </summary>
/// <param name="PermittedPaths">只返回这些子树（节点路径）中的客户端。为 <c>null</c> 时不限制。</param>
/// <param name="OrgNodeId">只返回此节点中的客户端。</param>
/// <param name="IncludeDescendants">指定 <paramref name="OrgNodeId"/> 时，是否包含后代节点中的客户端。</param>
/// <param name="Search">按显示名称、计算机名称、IP 模糊搜索，或按客户端 ID、CUID 精确搜索。</param>
/// <param name="ApprovalState">审批状态。</param>
/// <param name="Online">在线状态。</param>
/// <param name="Capability">只返回具有此能力的客户端。</param>
/// <param name="Offset">跳过的条数。</param>
/// <param name="Limit">返回的最大条数，1 到 <see cref="ClientService.MaxPageSize"/>。</param>
public record ClientQuery(
    IReadOnlyCollection<string>? PermittedPaths = null,
    Guid? OrgNodeId = null,
    bool IncludeDescendants = true,
    string? Search = null,
    ClientApprovalState? ApprovalState = null,
    bool? Online = null,
    string? Capability = null,
    int Offset = 0,
    int Limit = 50);

/// <summary>
/// 客户端查询结果。
/// </summary>
/// <param name="Items">当前页的客户端。</param>
/// <param name="Total">符合条件的客户端总数。</param>
public record ClientPage(IReadOnlyList<Client> Items, int Total);

/// <summary>
/// 一组节点中客户端的统计。
/// </summary>
/// <param name="Total">客户端总数。</param>
/// <param name="Approved">已批准的客户端数。</param>
/// <param name="Pending">等待审批的客户端数。</param>
/// <param name="Rejected">已拒绝的客户端数。</param>
/// <param name="Online">在线客户端数。</param>
/// <param name="Capabilities">每种能力在已批准的客户端中的覆盖数。</param>
public record ClientSummary(
    int Total,
    int Approved,
    int Pending,
    int Rejected,
    int Online,
    IReadOnlyDictionary<string, int> Capabilities);

/// <summary>
/// 客户端的管理操作。权限检查由调用方负责。
/// </summary>
public sealed class ClientService(AglaeaDbContext db, ClientSessionTracker sessions, IClientEventPublisher events)
{
    /// <summary>
    /// 每页最多返回的客户端数。
    /// </summary>
    public const int MaxPageSize = 500;

    /// <summary>
    /// 查询客户端，按显示名称（未设置时为计算机名称）排序。
    /// </summary>
    /// <exception cref="DomainException">参数无效，或节点不存在。</exception>
    public async Task<ClientPage> QueryAsync(ClientQuery query, CancellationToken cancellationToken = default)
    {
        if (query.Offset < 0 || query.Limit is < 1 or > MaxPageSize)
        {
            throw new DomainException(DomainErrorKind.Invalid, "client_query_invalid", "分页参数无效。");
        }

        var nodeIds = await ResolveNodeIdsAsync(query.PermittedPaths, query.OrgNodeId, query.IncludeDescendants,
            cancellationToken);
        var clients = db.Clients.AsNoTracking().Where(c => nodeIds.Contains(c.OrgNodeId));
        if (query.ApprovalState is { } approvalState)
        {
            clients = clients.Where(c => c.ApprovalState == approvalState);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            if (Guid.TryParse(search, out var id))
            {
                clients = clients.Where(c => c.Cuid == id || c.Id == id);
            }
            else
            {
                var pattern = "%" + EscapeLike(search) + "%";
                clients = clients.Where(c => EF.Functions.ILike(c.DisplayName!, pattern)
                                             || EF.Functions.ILike(c.ComputerName!, pattern)
                                             || EF.Functions.ILike(c.LastIp!, pattern));
            }
        }

        if (!string.IsNullOrWhiteSpace(query.Capability))
        {
            var capability = query.Capability.Trim();
            clients = clients.Where(c => c.Capabilities.Contains(capability));
        }

        if (query.Online is { } online)
        {
            var onlineCuids = sessions.GetOnlineCuids();
            clients = online
                ? clients.Where(c => onlineCuids.Contains(c.Cuid))
                : clients.Where(c => !onlineCuids.Contains(c.Cuid));
        }

        var total = await clients.CountAsync(cancellationToken);
        var items = await clients
            .OrderBy(c => c.DisplayName ?? c.ComputerName ?? "")
            .ThenBy(c => c.RegisteredAt)
            .ThenBy(c => c.Id)
            .Skip(query.Offset)
            .Take(query.Limit)
            .ToListAsync(cancellationToken);
        return new ClientPage(items, total);
    }

    /// <summary>
    /// 获取客户端。
    /// </summary>
    /// <exception cref="DomainException">客户端不存在。</exception>
    public async Task<Client> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        await db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, cancellationToken) ?? throw NotFound();

    /// <summary>
    /// 修改客户端的显示名称与备注。
    /// </summary>
    /// <exception cref="DomainException">客户端不存在，或参数无效。</exception>
    public async Task<Client> UpdateAsync(Guid id, string? displayName, string? note,
        CancellationToken cancellationToken = default)
    {
        displayName = Normalize(displayName, Client.MaxDisplayNameLength, "client_display_name_invalid",
            $"显示名称不能超过 {Client.MaxDisplayNameLength} 个字符。");
        note = Normalize(note, Client.MaxNoteLength, "client_note_invalid", $"备注不能超过 {Client.MaxNoteLength} 个字符。");

        var client = await FindAsync(id, cancellationToken);
        client.DisplayName = displayName;
        client.Note = note;
        await db.SaveChangesAsync(cancellationToken);
        events.Publish(ClientRegistry.ToEvent(ClientEventKind.Updated, client));
        return client;
    }

    /// <summary>
    /// 设置审批状态。拒绝客户端会关闭其会话。
    /// </summary>
    /// <exception cref="DomainException">客户端不存在，或状态无效。</exception>
    public async Task<Client> SetApprovalStateAsync(Guid id, ClientApprovalState state,
        CancellationToken cancellationToken = default)
    {
        if (state is not (ClientApprovalState.Approved or ClientApprovalState.Rejected))
        {
            throw new DomainException(DomainErrorKind.Invalid, "client_approval_state_invalid", "只能批准或拒绝客户端。");
        }

        var client = await FindAsync(id, cancellationToken);
        if (client.ApprovalState == state)
        {
            return client;
        }

        client.ApprovalState = state;
        await db.SaveChangesAsync(cancellationToken);
        if (state != ClientApprovalState.Approved)
        {
            CloseSession(client);
        }

        events.Publish(ClientRegistry.ToEvent(ClientEventKind.ApprovalChanged, client));
        return client;
    }

    /// <summary>
    /// 将客户端移动到其它节点。
    /// </summary>
    /// <exception cref="DomainException">客户端或节点不存在。</exception>
    public async Task<Client> MoveAsync(Guid id, Guid orgNodeId, CancellationToken cancellationToken = default)
    {
        var client = await FindAsync(id, cancellationToken);
        if (client.OrgNodeId == orgNodeId)
        {
            return client;
        }

        var previousOrgNodeId = client.OrgNodeId;
        client.OrgNodeId = orgNodeId;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException e) when (e.IsForeignKeyViolation())
        {
            throw new DomainException(DomainErrorKind.NotFound, "org_node_not_found", "节点不存在。");
        }

        sessions.SetOrgNode(client.Cuid, orgNodeId);
        events.Publish(ClientRegistry.ToEvent(ClientEventKind.Moved, client) with
        {
            PreviousOrgNodeId = previousOrgNodeId,
        });
        return client;
    }

    /// <summary>
    /// 删除客户端并关闭其会话。客户端重新注册后会作为新客户端出现。
    /// </summary>
    /// <exception cref="DomainException">客户端不存在。</exception>
    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var client = await FindAsync(id, cancellationToken);
        db.Clients.Remove(client);
        await db.SaveChangesAsync(cancellationToken);
        CloseSession(client);
        events.Publish(ClientRegistry.ToEvent(ClientEventKind.Removed, client));
    }

    /// <summary>
    /// 将客户端 <paramref name="sourceId"/> 合并到 <paramref name="targetId"/>，用于处理重装后 CUID 变化的电脑。
    /// </summary>
    /// <remarks>
    /// 目标客户端继承源客户端的节点、显示名称、备注与审批状态，源客户端被删除。插件收到
    /// <see cref="ClientEventKind.Merged"/> 事件后应迁移属于源客户端的数据。
    /// </remarks>
    /// <exception cref="DomainException">客户端不存在，或源与目标相同。</exception>
    public async Task<Client> MergeAsync(Guid sourceId, Guid targetId, CancellationToken cancellationToken = default)
    {
        if (sourceId == targetId)
        {
            throw new DomainException(DomainErrorKind.Invalid, "client_merge_same", "不能将客户端合并到自身。");
        }

        var source = await FindAsync(sourceId, cancellationToken);
        var target = await FindAsync(targetId, cancellationToken);
        var previousOrgNodeId = target.OrgNodeId;
        target.OrgNodeId = source.OrgNodeId;
        target.DisplayName = source.DisplayName ?? target.DisplayName;
        target.Note = source.Note ?? target.Note;
        target.ApprovalState = source.ApprovalState;
        db.Clients.Remove(source);
        await db.SaveChangesAsync(cancellationToken);

        CloseSession(source);
        if (target.ApprovalState == ClientApprovalState.Approved)
        {
            sessions.SetOrgNode(target.Cuid, target.OrgNodeId);
        }
        else
        {
            CloseSession(target);
        }

        events.Publish(ClientRegistry.ToEvent(ClientEventKind.Merged, source, mergedIntoClientId: target.Id) with
        {
            PreviousOrgNodeId = previousOrgNodeId == source.OrgNodeId ? null : previousOrgNodeId,
        });
        events.Publish(ClientRegistry.ToEvent(ClientEventKind.Updated, target));
        return target;
    }

    /// <summary>
    /// 获取与客户端硬件指纹相同的其它客户端（疑似同一台电脑重装），按注册时间排列。
    /// </summary>
    /// <exception cref="DomainException">客户端不存在。</exception>
    public async Task<IReadOnlyList<Client>> GetSuspectedDuplicatesAsync(Guid id,
        CancellationToken cancellationToken = default)
    {
        var client = await GetAsync(id, cancellationToken);
        if (client.HardwareFingerprint == null)
        {
            return [];
        }

        return await db.Clients.AsNoTracking()
            .Where(c => c.HardwareFingerprint == client.HardwareFingerprint && c.Id != id)
            .OrderBy(c => c.RegisteredAt)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// 在给定的硬件指纹中找出被多个客户端共用的指纹。
    /// </summary>
    public async Task<IReadOnlySet<string>> FindDuplicatedFingerprintsAsync(IEnumerable<string?> fingerprints,
        CancellationToken cancellationToken = default)
    {
        var candidates = fingerprints.OfType<string>().Distinct().ToList();
        if (candidates.Count == 0)
        {
            return new HashSet<string>();
        }

        var duplicated = await db.Clients
            .Where(c => c.HardwareFingerprint != null && candidates.Contains(c.HardwareFingerprint))
            .GroupBy(c => c.HardwareFingerprint!)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToListAsync(cancellationToken);
        return duplicated.ToHashSet();
    }

    /// <summary>
    /// 统计节点中的客户端。
    /// </summary>
    public async Task<ClientSummary> GetSummaryAsync(IReadOnlyCollection<Guid> orgNodeIds,
        CancellationToken cancellationToken = default)
    {
        var ids = orgNodeIds.ToList();
        var clients = await db.Clients.AsNoTracking()
            .Where(c => ids.Contains(c.OrgNodeId))
            .Select(c => new { c.Cuid, c.ApprovalState, c.Capabilities })
            .ToListAsync(cancellationToken);
        var capabilities = clients
            .Where(c => c.ApprovalState == ClientApprovalState.Approved)
            .SelectMany(c => c.Capabilities)
            .CountBy(c => c, StringComparer.Ordinal)
            .OrderBy(p => p.Key, StringComparer.Ordinal)
            .ToDictionary(StringComparer.Ordinal);
        return new ClientSummary(
            clients.Count,
            clients.Count(c => c.ApprovalState == ClientApprovalState.Approved),
            clients.Count(c => c.ApprovalState == ClientApprovalState.Pending),
            clients.Count(c => c.ApprovalState == ClientApprovalState.Rejected),
            clients.Count(c => sessions.IsOnline(c.Cuid)),
            capabilities);
    }

    private async Task<List<Guid>> ResolveNodeIdsAsync(IReadOnlyCollection<string>? permittedPaths, Guid? orgNodeId,
        bool includeDescendants, CancellationToken cancellationToken)
    {
        // 组织树节点数量有限，在内存中按路径筛选。
        var nodes = await db.OrgNodes.AsNoTracking()
            .Select(n => new { n.Id, n.Path })
            .ToListAsync(cancellationToken);
        var scope = nodes.AsEnumerable();
        if (permittedPaths != null)
        {
            scope = scope.Where(n => permittedPaths.Any(p => n.Path.StartsWith(p, StringComparison.Ordinal)));
        }

        if (orgNodeId != null)
        {
            var node = nodes.FirstOrDefault(n => n.Id == orgNodeId)
                       ?? throw new DomainException(DomainErrorKind.NotFound, "org_node_not_found", "节点不存在。");
            scope = includeDescendants
                ? scope.Where(n => n.Path.StartsWith(node.Path, StringComparison.Ordinal))
                : scope.Where(n => n.Id == node.Id);
        }

        return scope.Select(n => n.Id).ToList();
    }

    private void CloseSession(Client client)
    {
        if (sessions.CloseByCuid(client.Cuid) is { } session)
        {
            events.Publish(ClientRegistry.ToEvent(ClientEventKind.Offline, client, session.SessionId));
        }
    }

    private async Task<Client> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await db.Clients.FirstOrDefaultAsync(c => c.Id == id, cancellationToken) ?? throw NotFound();

    private static string? Normalize(string? value, int maxLength, string code, string message)
    {
        value = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        if (value?.Length > maxLength)
        {
            throw new DomainException(DomainErrorKind.Invalid, code, message);
        }

        return value;
    }

    private static string EscapeLike(string value) =>
        value.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");

    private static DomainException NotFound() =>
        new(DomainErrorKind.NotFound, "client_not_found", "客户端不存在。");
}
