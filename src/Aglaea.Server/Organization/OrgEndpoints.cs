using Aglaea.Kernel.Access;
using Aglaea.Kernel.Organization;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Aglaea.Server.Organization;

/// <summary>
/// 组织树与注册码端点。
/// </summary>
/// <remarks>
/// 在节点下创建子节点、修改节点需要在该节点上拥有管理组织架构的权限；移动、删除节点需要在其父节点上拥有该权限，
/// 因此被授权管理某个节点的用户不能删除或移走该节点本身。
/// </remarks>
public static class OrgEndpoints
{
    public static void MapOrgEndpoints(this IEndpointRouteBuilder api)
    {
        var org = api.MapGroup("/org").WithTags("Organization");
        org.MapGet("/nodes", ListNodesAsync).WithName("ListOrgNodes")
            .WithSummary("获取组织树").WithDescription("返回当前用户有授权的子树，以及这些子树的祖先节点（Accessible 为 false）。");
        org.MapPost("/nodes", CreateNodeAsync).WithName("CreateOrgNode").WithSummary("创建节点");
        org.MapPut("/nodes/{id:guid}", UpdateNodeAsync).WithName("UpdateOrgNode").WithSummary("修改节点");
        org.MapPost("/nodes/{id:guid}/move", MoveNodeAsync).WithName("MoveOrgNode").WithSummary("移动节点");
        org.MapDelete("/nodes/{id:guid}", DeleteNodeAsync).WithName("DeleteOrgNode").WithSummary("删除节点");

        org.MapGet("/nodes/{id:guid}/enrollment-codes", ListEnrollmentCodesAsync).WithName("ListEnrollmentCodes")
            .WithSummary("获取节点的注册码");
        org.MapPost("/nodes/{id:guid}/enrollment-codes", CreateEnrollmentCodeAsync).WithName("CreateEnrollmentCode")
            .WithSummary("创建注册码");
        org.MapPost("/enrollment-codes/{id:guid}/revoke", RevokeEnrollmentCodeAsync).WithName("RevokeEnrollmentCode")
            .WithSummary("作废注册码").WithDescription("已经使用此注册码加入的客户端不受影响。");
    }

    private static async Task<Ok<List<OrgNodeDto>>> ListNodesAsync(OrgService orgService, AccessControl access,
        CancellationToken cancellationToken)
    {
        var userAccess = await access.GetAccessAsync(cancellationToken);
        var nodes = await orgService.GetAllAsync(cancellationToken);
        var grantPaths = userAccess.Grants.Select(g => g.NodePath).ToList();
        var result = new List<OrgNodeDto>();
        foreach (var node in nodes)
        {
            if (userAccess.CanSee(node.Path))
            {
                result.Add(OrgNodeDto.From(node));
            }
            else if (grantPaths.Any(p => p.StartsWith(node.Path, StringComparison.Ordinal)))
            {
                result.Add(OrgNodeDto.From(node, accessible: false));
            }
        }

        return TypedResults.Ok(result);
    }

    private static async Task<Created<OrgNodeDto>> CreateNodeAsync(CreateOrgNodeRequest request,
        OrgService orgService, AccessControl access, CancellationToken cancellationToken)
    {
        await access.EnsurePermissionAsync(KernelPermissions.OrgManage, request.ParentId, cancellationToken);
        var node = await orgService.CreateAsync(request.ParentId, request.Name, request.Kind, request.SortOrder,
            cancellationToken);
        return TypedResults.Created($"/api/v1/org/nodes/{node.Id}", OrgNodeDto.From(node));
    }

    private static async Task<Ok<OrgNodeDto>> UpdateNodeAsync(Guid id, UpdateOrgNodeRequest request,
        OrgService orgService, AccessControl access, CancellationToken cancellationToken)
    {
        await access.EnsurePermissionAsync(KernelPermissions.OrgManage, id, cancellationToken);
        var node = await orgService.UpdateAsync(id, request.Name, request.Kind, request.SortOrder, cancellationToken);
        return TypedResults.Ok(OrgNodeDto.From(node));
    }

    private static async Task<Ok<OrgNodeDto>> MoveNodeAsync(Guid id, MoveOrgNodeRequest request,
        OrgService orgService, AccessControl access, CancellationToken cancellationToken)
    {
        var node = await orgService.GetAsync(id, cancellationToken);
        await EnsureParentPermissionAsync(node, access, cancellationToken);
        await access.EnsurePermissionAsync(KernelPermissions.OrgManage, request.ParentId, cancellationToken);
        var moved = await orgService.MoveAsync(id, request.ParentId, cancellationToken);
        return TypedResults.Ok(OrgNodeDto.From(moved));
    }

    private static async Task<NoContent> DeleteNodeAsync(Guid id, OrgService orgService, AccessControl access,
        CancellationToken cancellationToken)
    {
        var node = await orgService.GetAsync(id, cancellationToken);
        await EnsureParentPermissionAsync(node, access, cancellationToken);
        await orgService.DeleteAsync(id, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<List<EnrollmentCodeDto>>> ListEnrollmentCodesAsync(Guid id,
        EnrollmentCodeService codes, AccessControl access, TimeProvider time, CancellationToken cancellationToken)
    {
        await access.EnsurePermissionAsync(KernelPermissions.EnrollmentManage, id, cancellationToken);
        var now = time.GetUtcNow();
        return TypedResults.Ok((await codes.ListAsync(id, cancellationToken))
            .Select(c => EnrollmentCodeDto.From(c, now)).ToList());
    }

    private static async Task<Created<EnrollmentCodeDto>> CreateEnrollmentCodeAsync(Guid id,
        CreateEnrollmentCodeRequest request, EnrollmentCodeService codes, AccessControl access, TimeProvider time,
        CancellationToken cancellationToken)
    {
        await access.EnsurePermissionAsync(KernelPermissions.EnrollmentManage, id, cancellationToken);
        var code = await codes.CreateAsync(id, request.RequiresApproval, request.ExpiresAt, request.MaxUses,
            request.Note, access.UserId, cancellationToken);
        return TypedResults.Created($"/api/v1/org/nodes/{id}/enrollment-codes",
            EnrollmentCodeDto.From(code, time.GetUtcNow()));
    }

    private static async Task<NoContent> RevokeEnrollmentCodeAsync(Guid id, EnrollmentCodeService codes,
        AccessControl access, CancellationToken cancellationToken)
    {
        var code = await codes.GetAsync(id, cancellationToken);
        await access.EnsurePermissionAsync(KernelPermissions.EnrollmentManage, code.OrgNodeId, cancellationToken);
        await codes.RevokeAsync(id, cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>
    /// 移动、删除节点需要在父节点上拥有管理组织架构的权限。根节点没有父节点，相应操作由服务拒绝。
    /// </summary>
    private static Task EnsureParentPermissionAsync(OrgNode node, AccessControl access,
        CancellationToken cancellationToken) =>
        access.EnsurePermissionAsync(KernelPermissions.OrgManage, node.ParentId ?? node.Id, cancellationToken);
}
