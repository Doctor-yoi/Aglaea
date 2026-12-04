using Aglaea.Plugins.ClassIsland.Core.Data;
using Aglaea.PluginSdk.Organization;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Plugins.ClassIsland.Core.Configs;

/// <summary>
/// 从数据库中收集分配并计算客户端的有效配置。
/// </summary>
public sealed class EffectiveConfigService(ClassIslandCoreDbContext db, IOrgDirectory org)
{
    /// <summary>
    /// 计算客户端的有效配置。
    /// </summary>
    /// <param name="clientId">客户端 ID。</param>
    /// <param name="orgNodeId">客户端所属节点 ID。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task<EffectiveConfig> ResolveAsync(Guid clientId, Guid orgNodeId,
        CancellationToken cancellationToken = default)
    {
        var nodeIds = (await org.GetPathAsync(orgNodeId, cancellationToken)).Select(n => n.Id).ToList();
        var rows = await (
                from a in db.ConfigAssignments
                join o in db.ConfigObjects on a.ObjectId equals o.Id
                where (a.TargetType == ConfigTargetType.OrgNode && nodeIds.Contains(a.TargetId))
                      || (a.TargetType == ConfigTargetType.Client && a.TargetId == clientId)
                select new { a.TargetType, a.TargetId, Object = o })
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        var levels = nodeIds
            .Select(id => rows.Where(r => r.TargetType == ConfigTargetType.OrgNode && r.TargetId == id)
                .Select(r => r.Object))
            .Append(rows.Where(r => r.TargetType == ConfigTargetType.Client).Select(r => r.Object));
        return EffectiveConfigMerger.Merge(levels);
    }
}
