using System.Text.Json.Nodes;
using Aglaea.Plugins.ClassIsland.Core.Configs;
using Aglaea.Plugins.ClassIsland.Core.Data;
using Aglaea.Plugins.ClassIsland.Core.Manifests;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Auditing;
using Aglaea.PluginSdk.Clients;
using Aglaea.PluginSdk.Organization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Aglaea.Plugins.ClassIsland.Core.Api;

/// <summary>
/// 集控配置的管理端点。
/// </summary>
/// <remarks>
/// 配置对象是全局的，编辑需要在根节点上拥有 <see cref="CorePermissions.ConfigWrite"/>；
/// 分配需要在目标节点（或客户端所属节点）上拥有该权限。
/// </remarks>
internal static class CoreEndpoints
{
    public static void MapCoreEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/v1/classisland").WithTags("ClassIsland");
        api.MapGet("/settings", GetSettingsAsync).WithName("GetClassIslandSettings").WithSummary("获取集控设置");
        api.MapPut("/settings", UpdateSettingsAsync).WithName("UpdateClassIslandSettings").WithSummary("修改集控设置");

        api.MapGet("/objects", ListObjectsAsync).WithName("ListClassIslandConfigObjects").WithSummary("获取配置对象列表")
            .WithDescription("includeContent 为 true 时同时返回内容，用于批量编辑科目、按课表引用显示名称等。");
        api.MapPost("/objects", CreateObjectAsync).WithName("CreateClassIslandConfigObject").WithSummary("创建配置对象");
        api.MapGet("/objects/{id:guid}", GetObjectAsync).WithName("GetClassIslandConfigObject").WithSummary("获取配置对象");
        api.MapPut("/objects/{id:guid}", UpdateObjectAsync).WithName("UpdateClassIslandConfigObject")
            .WithSummary("修改配置对象");
        api.MapDelete("/objects/{id:guid}", DeleteObjectAsync).WithName("DeleteClassIslandConfigObject")
            .WithSummary("删除配置对象");
        api.MapPost("/objects/{id:guid}/assignments", AssignAsync).WithName("AssignClassIslandConfigObject")
            .WithSummary("分配配置对象");
        api.MapDelete("/assignments/{id:guid}", UnassignAsync).WithName("UnassignClassIslandConfigObject")
            .WithSummary("取消分配");

        api.MapGet("/org-nodes/{id:guid}/assignments", GetNodeAssignmentsAsync)
            .WithName("ListClassIslandNodeAssignments").WithSummary("获取直接分配给节点的配置");
        api.MapGet("/clients/{id:guid}/assignments", GetClientAssignmentsAsync)
            .WithName("ListClassIslandClientAssignments").WithSummary("获取直接分配给客户端的配置");
        api.MapGet("/clients/{id:guid}/effective", GetEffectiveAsync)
            .WithName("GetClassIslandEffectiveConfig")
            .WithSummary("获取客户端的有效配置")
            .WithDescription("返回客户端各数据源当前下发的内容与版本。");
    }

    private static async Task<Ok<ClassIslandSettingsDto>> GetSettingsAsync(ManifestService manifests,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(new ClassIslandSettingsDto((await manifests.GetSettingsAsync(cancellationToken))
            .OrganizationName));

    private static async Task<Ok<ClassIslandSettingsDto>> UpdateSettingsAsync(ClassIslandSettingsDto request,
        ManifestService manifests, IAccessControl access, CancellationToken cancellationToken)
    {
        await access.EnsureGlobalPermissionAsync(CorePermissions.SettingsManage, cancellationToken);
        var name = request.OrganizationName.Trim();
        if (name.Length is 0 or > 64)
        {
            throw new DomainException(DomainErrorKind.Invalid, "classisland_settings_invalid",
                "组织名称不能为空，且不超过 64 个字符。");
        }

        await manifests.SetSettingsAsync(new ClassIslandCoreSettings(name), cancellationToken);
        return TypedResults.Ok(new ClassIslandSettingsDto(name));
    }

    private static async Task<Ok<List<ConfigObjectSummaryDto>>> ListObjectsAsync(ConfigKind? kind,
        bool? includeContent, ConfigObjectService service, IAccessControl access,
        CancellationToken cancellationToken)
    {
        await EnsureCanReadAnyAsync(access, cancellationToken);
        return TypedResults.Ok((await service.ListAsync(kind, cancellationToken))
            .Select(o => o.ToSummary(includeContent == true)).ToList());
    }

    private static async Task<Ok<ConfigObjectDto>> GetObjectAsync(Guid id, ConfigObjectService service,
        IAccessControl access, CancellationToken cancellationToken)
    {
        await EnsureCanReadAnyAsync(access, cancellationToken);
        var obj = await service.GetAsync(id, cancellationToken);
        return TypedResults.Ok(obj.ToDto(await service.GetAssignmentsAsync(id, cancellationToken)));
    }

    private static async Task<Created<ConfigObjectDto>> CreateObjectAsync(CreateConfigObjectRequest request,
        ConfigObjectService service, IAccessControl access, IOrgDirectory org, IOperationLogScope operationLog,
        CancellationToken cancellationToken)
    {
        await access.EnsurePermissionAsync(CorePermissions.ConfigWrite, org.RootId, cancellationToken);
        var obj = await service.CreateAsync(request.Kind, request.Name, request.Key,
            request.Content.ToJsonString(), cancellationToken);
        Log(operationLog, obj, $"创建集控配置 {obj.Kind} {obj.Name}");
        return TypedResults.Created($"/api/v1/classisland/objects/{obj.Id}", obj.ToDto([]));
    }

    private static async Task<Ok<ConfigObjectDto>> UpdateObjectAsync(Guid id, UpdateConfigObjectRequest request,
        ConfigObjectService service, IAccessControl access, IOrgDirectory org, IOperationLogScope operationLog,
        CancellationToken cancellationToken)
    {
        await access.EnsurePermissionAsync(CorePermissions.ConfigWrite, org.RootId, cancellationToken);
        var obj = await service.UpdateAsync(id, request.Name, request.Content.ToJsonString(), cancellationToken);
        Log(operationLog, obj, $"修改集控配置 {obj.Kind} {obj.Name}");
        return TypedResults.Ok(obj.ToDto(await service.GetAssignmentsAsync(id, cancellationToken)));
    }

    private static async Task<NoContent> DeleteObjectAsync(Guid id, ConfigObjectService service,
        IAccessControl access, IOrgDirectory org, IOperationLogScope operationLog,
        CancellationToken cancellationToken)
    {
        await access.EnsurePermissionAsync(CorePermissions.ConfigWrite, org.RootId, cancellationToken);
        var obj = await service.GetAsync(id, cancellationToken);
        await service.DeleteAsync(id, cancellationToken);
        Log(operationLog, obj, $"删除集控配置 {obj.Kind} {obj.Name}");
        return TypedResults.NoContent();
    }

    private static async Task<Created<ConfigAssignmentDto>> AssignAsync(Guid id, AssignConfigRequest request,
        ConfigObjectService service, IAccessControl access, IClientDirectory clients,
        IOperationLogScope operationLog, CancellationToken cancellationToken)
    {
        var nodeId = await ResolveNodeAsync(request.TargetType, request.TargetId, clients, cancellationToken);
        await access.EnsurePermissionAsync(CorePermissions.ConfigWrite, nodeId, cancellationToken);
        var obj = await service.GetAsync(id, cancellationToken);
        var assignment = await service.AssignAsync(id, request.TargetType, request.TargetId, cancellationToken);
        Log(operationLog, obj, $"分配集控配置 {obj.Kind} {obj.Name}", nodeId);
        return TypedResults.Created($"/api/v1/classisland/assignments/{assignment.Id}", assignment.ToDto());
    }

    private static async Task<NoContent> UnassignAsync(Guid id, ConfigObjectService service, IAccessControl access,
        IClientDirectory clients, IOperationLogScope operationLog, CancellationToken cancellationToken)
    {
        var assignment = await service.GetAssignmentAsync(id, cancellationToken);
        var nodeId = await ResolveNodeAsync(assignment.TargetType, assignment.TargetId, clients, cancellationToken);
        await access.EnsurePermissionAsync(CorePermissions.ConfigWrite, nodeId, cancellationToken);
        var obj = await service.GetAsync(assignment.ObjectId, cancellationToken);
        await service.UnassignAsync(id, cancellationToken);
        Log(operationLog, obj, $"取消分配集控配置 {obj.Kind} {obj.Name}", nodeId);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<List<TargetAssignmentDto>>> GetNodeAssignmentsAsync(Guid id,
        ConfigObjectService service, IAccessControl access, CancellationToken cancellationToken)
    {
        await access.EnsurePermissionAsync(CorePermissions.ConfigRead, id, cancellationToken);
        return TypedResults.Ok(await GetTargetAssignmentsAsync(service, ConfigTargetType.OrgNode, id,
            cancellationToken));
    }

    private static async Task<Ok<List<TargetAssignmentDto>>> GetClientAssignmentsAsync(Guid id,
        ConfigObjectService service, IAccessControl access, IClientDirectory clients,
        CancellationToken cancellationToken)
    {
        var nodeId = await ResolveNodeAsync(ConfigTargetType.Client, id, clients, cancellationToken);
        await access.EnsurePermissionAsync(CorePermissions.ConfigRead, nodeId, cancellationToken);
        return TypedResults.Ok(await GetTargetAssignmentsAsync(service, ConfigTargetType.Client, id,
            cancellationToken));
    }

    private static async Task<Ok<List<EffectiveSourceDto>>> GetEffectiveAsync(Guid id, ManifestService manifests,
        IAccessControl access, IClientDirectory clients, CancellationToken cancellationToken)
    {
        var client = await clients.GetAsync(id, cancellationToken) ?? throw ClientNotFound();
        await access.EnsurePermissionAsync(CorePermissions.ConfigRead, client.OrgNodeId, cancellationToken);
        var snapshot = await manifests.RefreshAsync(client.ClientId, client.OrgNodeId, cancellationToken);
        return TypedResults.Ok(snapshot.Sources
            .Select(s => new EffectiveSourceDto(s.Key, s.Value.Version, JsonNode.Parse(s.Value.Content)!))
            .ToList());
    }

    private static async Task<List<TargetAssignmentDto>> GetTargetAssignmentsAsync(ConfigObjectService service,
        ConfigTargetType targetType, Guid targetId, CancellationToken cancellationToken) =>
        (await service.GetTargetAssignmentsAsync(targetType, targetId, cancellationToken))
        .Select(r => new TargetAssignmentDto(r.Assignment.ToDto(), r.Object.ToSummary()))
        .ToList();

    private static async Task<Guid> ResolveNodeAsync(ConfigTargetType targetType, Guid targetId,
        IClientDirectory clients, CancellationToken cancellationToken) =>
        targetType == ConfigTargetType.OrgNode
            ? targetId
            : (await clients.GetAsync(targetId, cancellationToken) ?? throw ClientNotFound()).OrgNodeId;

    private static async Task EnsureCanReadAnyAsync(IAccessControl access, CancellationToken cancellationToken)
    {
        if ((await access.GetPermittedSubtreesAsync(CorePermissions.ConfigRead, cancellationToken)).Count == 0)
        {
            throw new DomainException(DomainErrorKind.Forbidden, "access_denied", "没有查看集控配置的权限。");
        }
    }

    private static void Log(IOperationLogScope operationLog, ConfigObject obj, string summary, Guid? nodeId = null)
    {
        operationLog.TargetType = "classisland.config";
        operationLog.TargetId = obj.Id.ToString();
        operationLog.Summary = summary;
        operationLog.OrgNodeId = nodeId;
    }

    private static DomainException ClientNotFound() =>
        new(DomainErrorKind.NotFound, "client_not_found", "客户端不存在。");
}
