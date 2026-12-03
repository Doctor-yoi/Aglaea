using Aglaea.PluginSdk;
using System.Text.RegularExpressions;
using Aglaea.Kernel.Data;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Kernel.Organization;

/// <summary>
/// 组织树的查询与维护。
/// </summary>
/// <remarks>
/// 创建、移动、删除节点会改变树结构，这些操作通过数据库咨询锁串行执行，保证节点路径始终一致。
/// </remarks>
public sealed partial class OrgService(AglaeaDbContext db, TimeProvider time)
{
    // 组织树结构变更使用的咨询锁键。
    private const long TreeLockKey = 0x41676C6165610001;

    /// <summary>
    /// 获取全部节点，按同级排序与名称排列。
    /// </summary>
    public async Task<IReadOnlyList<OrgNode>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await db.OrgNodes.AsNoTracking()
            .OrderBy(n => n.SortOrder).ThenBy(n => n.Name)
            .ToListAsync(cancellationToken);

    /// <summary>
    /// 获取节点。
    /// </summary>
    /// <exception cref="DomainException">节点不存在。</exception>
    public async Task<OrgNode> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        await db.OrgNodes.AsNoTracking().FirstOrDefaultAsync(n => n.Id == id, cancellationToken)
        ?? throw NotFound();

    /// <summary>
    /// 获取节点及其全部后代节点的 ID。
    /// </summary>
    /// <exception cref="DomainException">节点不存在。</exception>
    public async Task<IReadOnlyList<Guid>> GetSubtreeIdsAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var node = await GetAsync(id, cancellationToken);
        return await db.OrgNodes.Where(n => n.Path.StartsWith(node.Path))
            .Select(n => n.Id)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// 判断 <paramref name="nodeId"/> 是否为 <paramref name="ancestorId"/> 本身或其后代。
    /// </summary>
    public async Task<bool> IsInSubtreeAsync(Guid ancestorId, Guid nodeId,
        CancellationToken cancellationToken = default)
    {
        var paths = await db.OrgNodes.Where(n => n.Id == ancestorId || n.Id == nodeId)
            .Select(n => new { n.Id, n.Path })
            .ToListAsync(cancellationToken);
        var ancestor = paths.FirstOrDefault(p => p.Id == ancestorId);
        var node = paths.FirstOrDefault(p => p.Id == nodeId);
        return ancestor != null && node != null && node.Path.StartsWith(ancestor.Path, StringComparison.Ordinal);
    }

    /// <summary>
    /// 创建节点。
    /// </summary>
    /// <exception cref="DomainException">父节点不存在、名称或类型无效，或同级节点中已有同名节点。</exception>
    public Task<OrgNode> CreateAsync(Guid parentId, string name, string kind, int sortOrder = 0,
        CancellationToken cancellationToken = default)
    {
        name = ValidateName(name);
        ValidateKind(kind);
        return db.InTransactionAsync(TreeLockKey, async () =>
        {
            var parent = await db.OrgNodes.FirstOrDefaultAsync(n => n.Id == parentId, cancellationToken)
                         ?? throw NotFound("父节点不存在。");
            await EnsureNameAvailableAsync(parentId, name, null, cancellationToken);

            var id = Guid.CreateVersion7();
            var node = new OrgNode
            {
                Id = id,
                ParentId = parentId,
                Name = name,
                Kind = kind,
                SortOrder = sortOrder,
                Path = parent.Path + OrgNode.PathSegment(id),
                CreatedAt = time.GetUtcNow(),
            };
            db.OrgNodes.Add(node);
            await db.SaveChangesAsync(cancellationToken);
            return node;
        }, cancellationToken);
    }

    /// <summary>
    /// 修改节点的名称、类型与排序。
    /// </summary>
    /// <exception cref="DomainException">节点不存在、名称或类型无效，或同级节点中已有同名节点。</exception>
    public async Task<OrgNode> UpdateAsync(Guid id, string name, string kind, int sortOrder,
        CancellationToken cancellationToken = default)
    {
        name = ValidateName(name);
        var node = await db.OrgNodes.FirstOrDefaultAsync(n => n.Id == id, cancellationToken) ?? throw NotFound();
        if (node.Id == OrgNode.RootId)
        {
            if (kind != OrgNodeKinds.Root)
            {
                throw new DomainException(DomainErrorKind.Invalid, "org_root_kind_immutable", "不能修改根节点的类型。");
            }
        }
        else
        {
            ValidateKind(kind);
        }

        await EnsureNameAvailableAsync(node.ParentId, name, node.Id, cancellationToken);
        node.Name = name;
        node.Kind = kind;
        node.SortOrder = sortOrder;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException e) when (e.IsUniqueViolation())
        {
            throw NameConflict();
        }

        return node;
    }

    /// <summary>
    /// 将节点及其子树移动到新的父节点下。
    /// </summary>
    /// <exception cref="DomainException">节点不存在、节点是根节点、目标是节点自身或其后代，或目标下已有同名节点。</exception>
    public Task<OrgNode> MoveAsync(Guid id, Guid newParentId, CancellationToken cancellationToken = default) =>
        db.InTransactionAsync(TreeLockKey, async () =>
        {
            var node = await db.OrgNodes.FirstOrDefaultAsync(n => n.Id == id, cancellationToken) ?? throw NotFound();
            if (node.Id == OrgNode.RootId)
            {
                throw new DomainException(DomainErrorKind.Invalid, "org_root_immovable", "不能移动根节点。");
            }

            var newParent = await db.OrgNodes.FirstOrDefaultAsync(n => n.Id == newParentId, cancellationToken)
                            ?? throw NotFound("目标父节点不存在。");
            if (newParent.Path.StartsWith(node.Path, StringComparison.Ordinal))
            {
                throw new DomainException(DomainErrorKind.Invalid, "org_move_into_descendant",
                    "不能将节点移动到它自身或它的子节点下。");
            }

            if (node.ParentId == newParentId)
            {
                return node;
            }

            await EnsureNameAvailableAsync(newParentId, node.Name, node.Id, cancellationToken);
            var oldPath = node.Path;
            var newPath = newParent.Path + OrgNode.PathSegment(node.Id);
            node.ParentId = newParentId;
            await db.SaveChangesAsync(cancellationToken);
            await db.OrgNodes.Where(n => n.Path.StartsWith(oldPath))
                .ExecuteUpdateAsync(s => s.SetProperty(n => n.Path, n => newPath + n.Path.Substring(oldPath.Length)),
                    cancellationToken);
            node.Path = newPath;
            db.Entry(node).Property(n => n.Path).IsModified = false;
            return node;
        }, cancellationToken);

    /// <summary>
    /// 删除没有子节点的节点。节点的注册码一并删除。
    /// </summary>
    /// <exception cref="DomainException">节点不存在、节点是根节点、节点有子节点，或节点仍被其它对象（如客户端）引用。</exception>
    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.InTransactionAsync(TreeLockKey, async () =>
        {
            var node = await db.OrgNodes.FirstOrDefaultAsync(n => n.Id == id, cancellationToken) ?? throw NotFound();
            if (node.Id == OrgNode.RootId)
            {
                throw new DomainException(DomainErrorKind.Invalid, "org_root_undeletable", "不能删除根节点。");
            }

            if (await db.OrgNodes.AnyAsync(n => n.ParentId == id, cancellationToken))
            {
                throw new DomainException(DomainErrorKind.Conflict, "org_node_has_children", "请先删除或移走该节点的子节点。");
            }

            db.OrgNodes.Remove(node);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException e) when (e.IsForeignKeyViolation())
            {
                throw new DomainException(DomainErrorKind.Conflict, "org_node_in_use", "该节点仍被客户端或授权引用，不能删除。");
            }

            return true;
        }, cancellationToken);

    private async Task EnsureNameAvailableAsync(Guid? parentId, string name, Guid? excludeId,
        CancellationToken cancellationToken)
    {
        if (await db.OrgNodes.AnyAsync(n => n.ParentId == parentId && n.Name == name && n.Id != excludeId,
                cancellationToken))
        {
            throw NameConflict();
        }
    }

    private static string ValidateName(string name)
    {
        name = name.Trim();
        if (name.Length is 0 or > OrgNode.MaxNameLength)
        {
            throw new DomainException(DomainErrorKind.Invalid, "org_node_name_invalid",
                $"节点名称不能为空，且不能超过 {OrgNode.MaxNameLength} 个字符。");
        }

        return name;
    }

    private static void ValidateKind(string kind)
    {
        if (kind == OrgNodeKinds.Root || !KindRegex().IsMatch(kind))
        {
            throw new DomainException(DomainErrorKind.Invalid, "org_node_kind_invalid",
                "节点类型只能由小写字母、数字和连字符组成，且不能为 root。");
        }
    }

    [GeneratedRegex("^[a-z][a-z0-9-]{0,31}$")]
    private static partial Regex KindRegex();

    private static DomainException NotFound(string message = "节点不存在。") =>
        new(DomainErrorKind.NotFound, "org_node_not_found", message);

    private static DomainException NameConflict() =>
        new(DomainErrorKind.Conflict, "org_node_name_conflict", "同一节点下已有同名节点。");
}
