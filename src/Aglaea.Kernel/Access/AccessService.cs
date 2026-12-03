using Aglaea.Kernel.Data;
using Aglaea.Kernel.Organization;
using Aglaea.PluginSdk;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Kernel.Access;

/// <summary>
/// 读取用户的权限快照。
/// </summary>
public sealed class AccessService(AglaeaDbContext db)
{
    /// <summary>
    /// 获取用户的权限快照。用户不存在时返回 <see cref="UserAccess.None"/>。
    /// </summary>
    /// <param name="userId">用户 ID。</param>
    /// <param name="includeDisabled">
    /// 为 <c>false</c> 时，已停用的用户返回 <see cref="UserAccess.None"/>，用于判断用户能做什么；
    /// 为 <c>true</c> 时返回已停用用户被授予的权限，用于判断其他用户能否管理该用户。
    /// </param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task<UserAccess> GetAccessAsync(Guid userId, bool includeDisabled = false,
        CancellationToken cancellationToken = default)
    {
        var user = await db.Users.Where(u => u.Id == userId)
            .Select(u => new { u.IsRoot, u.IsDisabled })
            .FirstOrDefaultAsync(cancellationToken);
        if (user == null || (user.IsDisabled && !includeDisabled))
        {
            return UserAccess.None;
        }

        if (user.IsRoot)
        {
            return new UserAccess(userId, true, []);
        }

        var rows = await db.RoleAssignments.Where(a => a.UserId == userId)
            .Select(a => new { a.Id, a.RoleId, a.OrgNodeId, a.OrgNode.Path, a.Role.Permissions })
            .ToListAsync(cancellationToken);
        return new UserAccess(userId, false, rows
            .Select(r => new AccessGrant(r.Id, r.RoleId, r.OrgNodeId, r.Path,
                r.Permissions.ToHashSet(StringComparer.Ordinal)))
            .ToList());
    }

    /// <summary>
    /// 获取节点路径。
    /// </summary>
    /// <exception cref="DomainException">节点不存在。</exception>
    public async Task<string> GetNodePathAsync(Guid orgNodeId, CancellationToken cancellationToken = default) =>
        await db.OrgNodes.Where(n => n.Id == orgNodeId).Select(n => n.Path).FirstOrDefaultAsync(cancellationToken)
        ?? throw new DomainException(DomainErrorKind.NotFound, "org_node_not_found", "节点不存在。");

    internal static DomainException Denied(string message = "没有权限执行此操作。") =>
        new(DomainErrorKind.Forbidden, "access_denied", message);
}
