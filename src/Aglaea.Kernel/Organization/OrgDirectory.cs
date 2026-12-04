using Aglaea.Kernel.Data;
using Aglaea.PluginSdk.Organization;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Kernel.Organization;

/// <summary>
/// 查询组织树的只读实现，供功能插件使用。
/// </summary>
internal sealed class OrgDirectory(AglaeaDbContext db) : IOrgDirectory
{
    public Guid RootId => OrgNode.RootId;

    public async Task<OrgNodeSnapshot?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var node = await db.OrgNodes.AsNoTracking().FirstOrDefaultAsync(n => n.Id == id, cancellationToken);
        return node == null ? null : ToSnapshot(node);
    }

    public async Task<IReadOnlyList<OrgNodeSnapshot>> GetPathAsync(Guid id,
        CancellationToken cancellationToken = default)
    {
        var node = await db.OrgNodes.AsNoTracking().FirstOrDefaultAsync(n => n.Id == id, cancellationToken);
        if (node == null)
        {
            return [];
        }

        var ids = ParsePath(node.Path);
        var nodes = await db.OrgNodes.AsNoTracking().Where(n => ids.Contains(n.Id)).ToListAsync(cancellationToken);
        return nodes.OrderBy(n => n.Path.Length).Select(ToSnapshot).ToList();
    }

    public async Task<IReadOnlyList<Guid>> GetSubtreeIdsAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var path = await db.OrgNodes.AsNoTracking().Where(n => n.Id == id).Select(n => n.Path)
            .FirstOrDefaultAsync(cancellationToken);
        if (path == null)
        {
            return [];
        }

        return await db.OrgNodes.AsNoTracking().Where(n => n.Path.StartsWith(path)).Select(n => n.Id)
            .ToListAsync(cancellationToken);
    }

    private static OrgNodeSnapshot ToSnapshot(OrgNode node)
    {
        var ids = ParsePath(node.Path);
        return new OrgNodeSnapshot(node.Id, node.ParentId, node.Name, node.Kind, ids[..^1]);
    }

    private static List<Guid> ParsePath(string path) =>
        path.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(s => Guid.ParseExact(s, "N")).ToList();
}
