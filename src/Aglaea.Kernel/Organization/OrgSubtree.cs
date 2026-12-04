using Aglaea.Kernel.Data;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Kernel.Organization;

/// <summary>
/// 按节点路径解析子树。
/// </summary>
internal static class OrgSubtree
{
    /// <summary>
    /// 获取指定节点（以及其后代节点）中、位于授权子树内的节点 ID。
    /// </summary>
    /// <param name="db">数据库上下文。</param>
    /// <param name="permittedPaths">授权子树的路径。为 null 时不限制。</param>
    /// <param name="orgNodeIds">节点。为 null 时表示整棵树。不存在的节点被忽略。</param>
    /// <param name="includeDescendants">是否包含后代节点。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public static async Task<List<Guid>> ResolveAsync(AglaeaDbContext db, IReadOnlyCollection<string>? permittedPaths,
        IReadOnlyCollection<Guid>? orgNodeIds, bool includeDescendants, CancellationToken cancellationToken)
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

        if (orgNodeIds != null)
        {
            var roots = nodes.Where(n => orgNodeIds.Contains(n.Id)).Select(n => n.Path).ToList();
            scope = includeDescendants
                ? scope.Where(n => roots.Any(r => n.Path.StartsWith(r, StringComparison.Ordinal)))
                : scope.Where(n => orgNodeIds.Contains(n.Id));
        }

        return scope.Select(n => n.Id).ToList();
    }
}
