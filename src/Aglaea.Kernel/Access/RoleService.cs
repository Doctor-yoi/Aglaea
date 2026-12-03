using Aglaea.Kernel.Data;
using Aglaea.Kernel.Organization;
using Aglaea.PluginSdk;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Kernel.Access;

/// <summary>
/// 角色与授权的管理。
/// </summary>
/// <remarks>
/// 所有修改操作都检查操作者的权限，防止越权：
/// <list type="bullet">
/// <item>创建、修改、删除角色需要管理角色的全局权限，且操作者在全局拥有角色修改前后的全部权限。</item>
/// <item>授予、撤销角色需要在该节点上拥有授予角色的权限，且拥有该角色的全部权限。</item>
/// <item>root 用户拥有全部权限，不能被授予角色。</item>
/// </list>
/// </remarks>
public sealed class RoleService(AglaeaDbContext db, PermissionRegistry registry, AccessService accessService,
    TimeProvider time)
{
    /// <summary>
    /// 获取全部角色，内置角色在前。
    /// </summary>
    public async Task<IReadOnlyList<Role>> ListRolesAsync(CancellationToken cancellationToken = default) =>
        await db.Roles.AsNoTracking()
            .OrderByDescending(r => r.IsBuiltin).ThenBy(r => r.Name)
            .ToListAsync(cancellationToken);

    /// <summary>
    /// 获取角色。
    /// </summary>
    /// <exception cref="DomainException">角色不存在。</exception>
    public async Task<Role> GetRoleAsync(Guid id, CancellationToken cancellationToken = default) =>
        await db.Roles.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, cancellationToken)
        ?? throw RoleNotFound();

    /// <summary>
    /// 创建角色。
    /// </summary>
    /// <exception cref="DomainException">参数无效、名称重复，或操作者无权创建。</exception>
    public async Task<Role> CreateRoleAsync(UserAccess actor, string name, string? description,
        IEnumerable<string> permissions, CancellationToken cancellationToken = default)
    {
        EnsureCanManageRoles(actor);
        var role = new Role
        {
            Id = Guid.CreateVersion7(),
            Name = ValidateName(name),
            Description = ValidateDescription(description),
            Permissions = ValidatePermissions(actor, permissions),
            CreatedAt = time.GetUtcNow(),
        };
        db.Roles.Add(role);
        await SaveRoleAsync(cancellationToken);
        return role;
    }

    /// <summary>
    /// 修改角色。
    /// </summary>
    /// <exception cref="DomainException">角色不存在、是内置角色、参数无效、名称重复，或操作者无权修改。</exception>
    public async Task<Role> UpdateRoleAsync(UserAccess actor, Guid id, string name, string? description,
        IEnumerable<string> permissions, CancellationToken cancellationToken = default)
    {
        EnsureCanManageRoles(actor);
        var role = await FindMutableRoleAsync(actor, id, cancellationToken);
        role.Name = ValidateName(name);
        role.Description = ValidateDescription(description);
        role.Permissions = ValidatePermissions(actor, permissions);
        await SaveRoleAsync(cancellationToken);
        return role;
    }

    /// <summary>
    /// 删除没有被授予的角色。
    /// </summary>
    /// <exception cref="DomainException">角色不存在、是内置角色、仍被授予给用户，或操作者无权删除。</exception>
    public async Task DeleteRoleAsync(UserAccess actor, Guid id, CancellationToken cancellationToken = default)
    {
        EnsureCanManageRoles(actor);
        var role = await FindMutableRoleAsync(actor, id, cancellationToken);
        db.Roles.Remove(role);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException e) when (e.IsForeignKeyViolation())
        {
            throw new DomainException(DomainErrorKind.Conflict, "role_in_use", "该角色仍被授予给用户，请先撤销相关授权。");
        }
    }

    /// <summary>
    /// 查询授权。
    /// </summary>
    /// <param name="userId">只返回此用户的授权。</param>
    /// <param name="orgNodeId">只返回在此节点上的授权。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task<IReadOnlyList<RoleAssignment>> ListAssignmentsAsync(Guid? userId = null, Guid? orgNodeId = null,
        CancellationToken cancellationToken = default)
    {
        var query = db.RoleAssignments.AsNoTracking()
            .Include(a => a.User).Include(a => a.Role).Include(a => a.OrgNode)
            .AsQueryable();
        if (userId != null)
        {
            query = query.Where(a => a.UserId == userId);
        }

        if (orgNodeId != null)
        {
            query = query.Where(a => a.OrgNodeId == orgNodeId);
        }

        return await query.OrderBy(a => a.CreatedAt).ToListAsync(cancellationToken);
    }

    /// <summary>
    /// 在节点上为用户授予角色。
    /// </summary>
    /// <exception cref="DomainException">用户、角色或节点不存在，用户是 root，已有相同授权，或操作者无权授予。</exception>
    public async Task<RoleAssignment> AssignAsync(UserAccess actor, Guid userId, Guid roleId, Guid orgNodeId,
        CancellationToken cancellationToken = default)
    {
        var user = await db.Users.Where(u => u.Id == userId).Select(u => new { u.IsRoot })
                       .FirstOrDefaultAsync(cancellationToken)
                   ?? throw new DomainException(DomainErrorKind.NotFound, "user_not_found", "用户不存在。");
        if (user.IsRoot)
        {
            throw new DomainException(DomainErrorKind.Invalid, "user_root_immutable", "root 用户拥有全部权限，不能授予角色。");
        }

        var role = await GetRoleAsync(roleId, cancellationToken);
        var nodePath = await accessService.GetNodePathAsync(orgNodeId, cancellationToken);
        if (!actor.CanGrant(role.Permissions, nodePath))
        {
            throw AccessService.Denied("只能在自己有权授予角色的节点上，授予自己拥有全部权限的角色。");
        }

        var assignment = new RoleAssignment
        {
            Id = Guid.CreateVersion7(),
            UserId = userId,
            RoleId = roleId,
            OrgNodeId = orgNodeId,
            CreatedByUserId = actor.UserId == Guid.Empty ? null : actor.UserId,
            CreatedAt = time.GetUtcNow(),
        };
        db.RoleAssignments.Add(assignment);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException e) when (e.IsUniqueViolation())
        {
            throw new DomainException(DomainErrorKind.Conflict, "role_assignment_exists", "该用户已在此节点上拥有该角色。");
        }

        return assignment;
    }

    /// <summary>
    /// 撤销授权。只能撤销自己可以授予的授权。
    /// </summary>
    /// <exception cref="DomainException">授权不存在，或操作者无权撤销。</exception>
    public async Task RevokeAsync(UserAccess actor, Guid assignmentId, CancellationToken cancellationToken = default)
    {
        var assignment = await db.RoleAssignments.Include(a => a.Role).Include(a => a.OrgNode)
                             .FirstOrDefaultAsync(a => a.Id == assignmentId, cancellationToken)
                         ?? throw new DomainException(DomainErrorKind.NotFound, "role_assignment_not_found", "授权不存在。");
        if (!actor.CanGrant(assignment.Role.Permissions, assignment.OrgNode.Path))
        {
            throw AccessService.Denied("只能撤销自己可以授予的授权。");
        }

        db.RoleAssignments.Remove(assignment);
        await db.SaveChangesAsync(cancellationToken);
    }

    private static void EnsureCanManageRoles(UserAccess actor)
    {
        if (!actor.Has(KernelPermissions.RolesManage, OrgNode.RootPath))
        {
            throw AccessService.Denied();
        }
    }

    private async Task<Role> FindMutableRoleAsync(UserAccess actor, Guid id, CancellationToken cancellationToken)
    {
        var role = await db.Roles.FirstOrDefaultAsync(r => r.Id == id, cancellationToken) ?? throw RoleNotFound();
        if (role.IsBuiltin)
        {
            throw new DomainException(DomainErrorKind.Invalid, "role_builtin_immutable", "不能修改或删除内置角色。");
        }

        if (!actor.HasAll(role.Permissions, OrgNode.RootPath))
        {
            throw AccessService.Denied("不能修改包含自己没有的权限的角色。");
        }

        return role;
    }

    private List<string> ValidatePermissions(UserAccess actor, IEnumerable<string> permissions)
    {
        var list = permissions.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var unknown = list.FirstOrDefault(p => !registry.Contains(p));
        if (unknown != null)
        {
            throw new DomainException(DomainErrorKind.Invalid, "role_permission_unknown", $"权限点 {unknown} 不存在。");
        }

        if (!actor.HasAll(list, OrgNode.RootPath))
        {
            throw AccessService.Denied("不能为角色添加自己没有的权限。");
        }

        return list;
    }

    private async Task SaveRoleAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException e) when (e.IsUniqueViolation())
        {
            throw new DomainException(DomainErrorKind.Conflict, "role_name_conflict", "已有同名角色。");
        }
    }

    private static string ValidateName(string name)
    {
        name = name.Trim();
        if (name.Length is 0 or > Role.MaxNameLength)
        {
            throw new DomainException(DomainErrorKind.Invalid, "role_name_invalid",
                $"角色名称不能为空，且不能超过 {Role.MaxNameLength} 个字符。");
        }

        return name;
    }

    private static string? ValidateDescription(string? description)
    {
        description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (description?.Length > Role.MaxDescriptionLength)
        {
            throw new DomainException(DomainErrorKind.Invalid, "role_description_invalid",
                $"角色描述不能超过 {Role.MaxDescriptionLength} 个字符。");
        }

        return description;
    }

    private static DomainException RoleNotFound() =>
        new(DomainErrorKind.NotFound, "role_not_found", "角色不存在。");
}
