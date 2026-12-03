using Aglaea.Kernel.Access;
using Aglaea.Kernel.Organization;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Aglaea.Server.Access;

/// <summary>
/// 权限点、角色与授权端点。
/// </summary>
public static class AccessEndpoints
{
    public static void MapAccessEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGet("/auth/me/access", GetMyAccessAsync).WithTags("Auth").WithName("GetMyAccess")
            .WithSummary("获取当前用户的权限");
        api.MapGet("/permissions", (PermissionRegistry registry) => TypedResults.Ok(registry.All))
            .WithTags("Roles").WithName("ListPermissions").WithSummary("获取全部权限点");

        var roles = api.MapGroup("/roles").WithTags("Roles");
        roles.MapGet("/", ListRolesAsync).WithName("ListRoles").WithSummary("获取全部角色");
        roles.MapPost("/", CreateRoleAsync).WithName("CreateRole").WithSummary("创建角色");
        roles.MapPut("/{id:guid}", UpdateRoleAsync).WithName("UpdateRole").WithSummary("修改角色");
        roles.MapDelete("/{id:guid}", DeleteRoleAsync).WithName("DeleteRole").WithSummary("删除角色");

        var assignments = api.MapGroup("/role-assignments").WithTags("Roles");
        assignments.MapGet("/", ListAssignmentsAsync).WithName("ListRoleAssignments")
            .WithSummary("查询授权").WithDescription("只返回当前用户可以授予角色的节点上的授权、当前用户自己的授权；拥有管理用户全局权限时返回全部授权。");
        assignments.MapPost("/", AssignAsync).WithName("CreateRoleAssignment").WithSummary("授予角色");
        assignments.MapDelete("/{id:guid}", RevokeAsync).WithName("DeleteRoleAssignment").WithSummary("撤销授权");
    }

    private static async Task<Ok<MyAccessDto>> GetMyAccessAsync(AccessControl access,
        CancellationToken cancellationToken)
    {
        var userAccess = await access.GetAccessAsync(cancellationToken);
        return TypedResults.Ok(new MyAccessDto(userAccess.IsRoot, userAccess.Grants
            .Select(g => new GrantDto(g.AssignmentId, g.RoleId, g.OrgNodeId, g.Permissions.Order().ToList()))
            .ToList()));
    }

    private static async Task<Ok<List<RoleDto>>> ListRolesAsync(RoleService roles,
        CancellationToken cancellationToken) =>
        TypedResults.Ok((await roles.ListRolesAsync(cancellationToken)).Select(RoleDto.From).ToList());

    private static async Task<Created<RoleDto>> CreateRoleAsync(SaveRoleRequest request, RoleService roles,
        AccessControl access, CancellationToken cancellationToken)
    {
        var role = await roles.CreateRoleAsync(await access.GetAccessAsync(cancellationToken), request.Name,
            request.Description, request.Permissions, cancellationToken);
        return TypedResults.Created($"/api/v1/roles/{role.Id}", RoleDto.From(role));
    }

    private static async Task<Ok<RoleDto>> UpdateRoleAsync(Guid id, SaveRoleRequest request, RoleService roles,
        AccessControl access, CancellationToken cancellationToken)
    {
        var role = await roles.UpdateRoleAsync(await access.GetAccessAsync(cancellationToken), id, request.Name,
            request.Description, request.Permissions, cancellationToken);
        return TypedResults.Ok(RoleDto.From(role));
    }

    private static async Task<NoContent> DeleteRoleAsync(Guid id, RoleService roles, AccessControl access,
        CancellationToken cancellationToken)
    {
        await roles.DeleteRoleAsync(await access.GetAccessAsync(cancellationToken), id, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<List<RoleAssignmentDto>>> ListAssignmentsAsync(Guid? userId, Guid? orgNodeId,
        RoleService roles, AccessControl access, CancellationToken cancellationToken)
    {
        var actor = await access.GetAccessAsync(cancellationToken);
        var seeAll = actor.Has(KernelPermissions.UsersManage, OrgNode.RootPath);
        var assignments = await roles.ListAssignmentsAsync(userId, orgNodeId, cancellationToken);
        return TypedResults.Ok(assignments
            .Where(a => seeAll || a.UserId == actor.UserId || actor.Has(KernelPermissions.RolesAssign, a.OrgNode.Path))
            .Select(RoleAssignmentDto.From)
            .ToList());
    }

    private static async Task<Created<RoleAssignmentDto>> AssignAsync(CreateRoleAssignmentRequest request,
        RoleService roles, AccessControl access, CancellationToken cancellationToken)
    {
        var assignment = await roles.AssignAsync(await access.GetAccessAsync(cancellationToken), request.UserId,
            request.RoleId, request.OrgNodeId, cancellationToken);
        var created = (await roles.ListAssignmentsAsync(request.UserId, request.OrgNodeId, cancellationToken))
            .Single(a => a.Id == assignment.Id);
        return TypedResults.Created($"/api/v1/role-assignments/{assignment.Id}", RoleAssignmentDto.From(created));
    }

    private static async Task<NoContent> RevokeAsync(Guid id, RoleService roles, AccessControl access,
        CancellationToken cancellationToken)
    {
        await roles.RevokeAsync(await access.GetAccessAsync(cancellationToken), id, cancellationToken);
        return TypedResults.NoContent();
    }
}
