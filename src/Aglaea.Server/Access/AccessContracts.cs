using Aglaea.Kernel.Access;

namespace Aglaea.Server.Access;

/// <summary>
/// 当前用户的权限。前端据此决定显示哪些操作。
/// </summary>
/// <param name="IsRoot">是否为 root 用户。root 用户拥有全部权限。</param>
/// <param name="Grants">当前用户的授权，每项授权对节点的整个子树生效。</param>
public record MyAccessDto(bool IsRoot, IReadOnlyList<GrantDto> Grants);

/// <summary>
/// 一项授权。
/// </summary>
/// <param name="Permissions">角色包含的权限点。<c>*</c> 表示全部权限。</param>
public record GrantDto(Guid AssignmentId, Guid RoleId, Guid OrgNodeId, IReadOnlyList<string> Permissions);

/// <summary>
/// 角色。
/// </summary>
public record RoleDto(Guid Id, string Name, string? Description, IReadOnlyList<string> Permissions, bool IsBuiltin)
{
    internal static RoleDto From(Role role) =>
        new(role.Id, role.Name, role.Description, role.Permissions, role.IsBuiltin);
}

/// <summary>
/// 创建或修改角色请求。
/// </summary>
public record SaveRoleRequest(string Name, string? Description, IReadOnlyList<string> Permissions);

/// <summary>
/// 授权。
/// </summary>
public record RoleAssignmentDto(
    Guid Id,
    Guid UserId,
    string UserName,
    Guid RoleId,
    string RoleName,
    Guid OrgNodeId,
    string OrgNodeName,
    DateTimeOffset CreatedAt)
{
    internal static RoleAssignmentDto From(RoleAssignment a) =>
        new(a.Id, a.UserId, a.User.UserName!, a.RoleId, a.Role.Name, a.OrgNodeId, a.OrgNode.Name, a.CreatedAt);
}

/// <summary>
/// 授予角色请求。
/// </summary>
public record CreateRoleAssignmentRequest(Guid UserId, Guid RoleId, Guid OrgNodeId);
