using Aglaea.Plugins.ClassIsland.ClientPlugins.Data;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Auditing;
using Aglaea.PluginSdk.Clients;
using Aglaea.PluginSdk.Organization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Plugins.ClassIsland.ClientPlugins.Api;

/// <summary>
/// 客户端插件管理端点。
/// </summary>
/// <remarks>
/// 查看需要在目标节点（或目标客户端所属节点）上拥有 <see cref="ClientPluginPermissions.Read"/>，
/// 分配、取消分配与重新推送需要 <see cref="ClientPluginPermissions.Manage"/>。
/// </remarks>
internal static class ClientPluginEndpoints
{
    public static void MapClientPluginEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/v1/classisland/client-plugins").WithTags("ClassIsland");
        api.MapGet("/packages", ListPackagesAsync).WithName("ListClassIslandClientPluginPackages")
            .WithSummary("获取可下发的客户端插件")
            .WithDescription("列出已加载的服务端插件内嵌的客户端插件包。上传或更新服务端插件后需要重启才会出现在这里。");
        api.MapGet("/assignments", ListAssignmentsAsync).WithName("ListClassIslandClientPluginAssignments")
            .WithSummary("获取分配")
            .WithDescription("指定 clientId 时返回对该客户端生效的分配（含继承自上级节点的）；指定 orgNodeId 时返回直接分配给该节点的；都不指定时返回有权查看的全部分配。");
        api.MapPost("/assignments", CreateAssignmentAsync).WithName("CreateClassIslandClientPluginAssignment")
            .WithSummary("分配客户端插件")
            .WithDescription("分配后，目标下在线且支持安装插件的客户端会立即收到安装指令，离线的在上线时安装。");
        api.MapDelete("/assignments/{id:guid}", DeleteAssignmentAsync)
            .WithName("DeleteClassIslandClientPluginAssignment").WithSummary("取消分配")
            .WithDescription("不再被任何分配覆盖的客户端会卸载由集控安装的该插件。");
        api.MapGet("/installations", ListInstallationsAsync).WithName("ListClassIslandClientPluginInstallations")
            .WithSummary("获取安装状态");
        api.MapPost("/clients/{clientId:guid}/sync", SyncClientAsync).WithName("SyncClassIslandClientPlugins")
            .WithSummary("重新推送")
            .WithDescription("立即对齐客户端的客户端插件，未完成、被拒绝或失败的安装会重新推送。");
    }

    private static async Task<Ok<List<ClientPluginPackageDto>>> ListPackagesAsync(ClientPluginCatalog catalog,
        IAccessControl access, CancellationToken cancellationToken)
    {
        await EnsureAnyAsync(access, ClientPluginPermissions.Read, cancellationToken);
        return TypedResults.Ok(catalog.List().Select(e => new ClientPluginPackageDto(e.Package.PluginId,
            e.Package.Name, e.Package.Version, e.Description, e.Package.Size,
            Convert.ToHexStringLower(e.Package.Sha256), e.Package.MinClientVersion, e.SourcePluginId,
            e.SourcePluginName)).ToList());
    }

    private static async Task<Ok<List<ClientPluginAssignmentDto>>> ListAssignmentsAsync(Guid? orgNodeId,
        Guid? clientId, ClientPluginsDbContext db, ClientPluginCatalog catalog, IAccessControl access,
        IClientDirectory clients, IOrgDirectory orgs, CancellationToken cancellationToken)
    {
        var names = new TargetNames(clients, orgs);
        if (clientId is { } cid)
        {
            var client = await clients.GetAsync(cid, cancellationToken) ??
                         throw new DomainException(DomainErrorKind.NotFound, "client_not_found", "客户端不存在。");
            await access.EnsurePermissionAsync(ClientPluginPermissions.Read, client.OrgNodeId, cancellationToken);
            var nodeIds = (await orgs.GetPathAsync(client.OrgNodeId, cancellationToken)).Select(n => n.Id).ToList();
            var effective = await db.Assignments.AsNoTracking()
                .Where(a => a.TargetType == ClientPluginTargetType.OrgNode && nodeIds.Contains(a.TargetId) ||
                            a.TargetType == ClientPluginTargetType.Client && a.TargetId == cid)
                .OrderBy(a => a.PluginId).ToListAsync(cancellationToken);
            var result = new List<ClientPluginAssignmentDto>();
            foreach (var a in effective)
            {
                result.Add(await ToDtoAsync(a, catalog, names,
                    a.TargetType == ClientPluginTargetType.OrgNode && a.TargetId != client.OrgNodeId,
                    cancellationToken));
            }

            return TypedResults.Ok(result);
        }

        if (orgNodeId is { } nodeId)
        {
            await access.EnsurePermissionAsync(ClientPluginPermissions.Read, nodeId, cancellationToken);
        }
        else
        {
            await EnsureAnyAsync(access, ClientPluginPermissions.Read, cancellationToken);
        }

        var query = db.Assignments.AsNoTracking();
        if (orgNodeId is { } id)
        {
            query = query.Where(a => a.TargetType == ClientPluginTargetType.OrgNode && a.TargetId == id);
        }

        var assignments = await query.OrderBy(a => a.PluginId).ThenBy(a => a.CreatedAt)
            .ToListAsync(cancellationToken);
        var permission = new PermissionCache(access, clients, ClientPluginPermissions.Read);
        var list = new List<ClientPluginAssignmentDto>();
        foreach (var a in assignments)
        {
            if (orgNodeId != null || await permission.CanAccessTargetAsync(a.TargetType, a.TargetId, cancellationToken))
            {
                list.Add(await ToDtoAsync(a, catalog, names, false, cancellationToken));
            }
        }

        return TypedResults.Ok(list);
    }

    private static async Task<Created<ClientPluginAssignmentDto>> CreateAssignmentAsync(
        CreateClientPluginAssignmentRequest request, ClientPluginsDbContext db, ClientPluginCatalog catalog,
        IAccessControl access, IClientDirectory clients, IOrgDirectory orgs, ClientPluginReconciler reconciler,
        IOperationLogScope operationLog, TimeProvider time, CancellationToken cancellationToken)
    {
        if (catalog.Get(request.PluginId ?? "") is not { } entry)
        {
            throw new DomainException(DomainErrorKind.Invalid, "client_plugin_not_found", "没有可下发的该客户端插件。");
        }

        var nodeId = await ResolveTargetNodeAsync(request.TargetType, request.TargetId, clients, orgs,
            cancellationToken);
        await access.EnsurePermissionAsync(ClientPluginPermissions.Manage, nodeId, cancellationToken);
        if (await db.Assignments.AnyAsync(a => a.PluginId == request.PluginId &&
                                               a.TargetType == request.TargetType &&
                                               a.TargetId == request.TargetId, cancellationToken))
        {
            throw new DomainException(DomainErrorKind.Conflict, "already_assigned", "该客户端插件已分配给此目标。");
        }

        var assignment = new ClientPluginAssignment
        {
            Id = Guid.CreateVersion7(),
            PluginId = entry.Package.PluginId,
            TargetType = request.TargetType,
            TargetId = request.TargetId,
            CreatedBy = access.UserId,
            CreatedAt = time.GetUtcNow(),
        };
        db.Assignments.Add(assignment);
        await db.SaveChangesAsync(cancellationToken);
        await EnqueueTargetAsync(reconciler, clients, assignment, cancellationToken);

        var dto = await ToDtoAsync(assignment, catalog, new TargetNames(clients, orgs), false, cancellationToken);
        operationLog.TargetType = "classisland.client-plugin";
        operationLog.TargetId = assignment.PluginId;
        operationLog.OrgNodeId = nodeId;
        operationLog.Summary = $"分配客户端插件 {entry.Package.Name} 给 {dto.TargetName}";
        return TypedResults.Created($"/api/v1/classisland/client-plugins/assignments/{assignment.Id}", dto);
    }

    private static async Task<NoContent> DeleteAssignmentAsync(Guid id, ClientPluginsDbContext db,
        ClientPluginCatalog catalog, IAccessControl access, IClientDirectory clients, IOrgDirectory orgs,
        ClientPluginReconciler reconciler, IOperationLogScope operationLog, CancellationToken cancellationToken)
    {
        var assignment = await db.Assignments.FirstOrDefaultAsync(a => a.Id == id, cancellationToken) ??
                         throw new DomainException(DomainErrorKind.NotFound, "assignment_not_found", "分配不存在。");
        Guid? nodeId = assignment.TargetType == ClientPluginTargetType.OrgNode
            ? assignment.TargetId
            : (await clients.GetAsync(assignment.TargetId, cancellationToken))?.OrgNodeId;
        if (nodeId is { } node)
        {
            await access.EnsurePermissionAsync(ClientPluginPermissions.Manage, node, cancellationToken);
        }
        else
        {
            await access.EnsureGlobalPermissionAsync(ClientPluginPermissions.Manage, cancellationToken);
        }

        var dto = await ToDtoAsync(assignment, catalog, new TargetNames(clients, orgs), false, cancellationToken);
        db.Assignments.Remove(assignment);
        await db.SaveChangesAsync(cancellationToken);
        await EnqueueTargetAsync(reconciler, clients, assignment, cancellationToken);

        operationLog.TargetType = "classisland.client-plugin";
        operationLog.TargetId = assignment.PluginId;
        operationLog.OrgNodeId = nodeId;
        operationLog.Summary = $"取消分配客户端插件 {dto.PluginName ?? dto.PluginId}（{dto.TargetName}）";
        return TypedResults.NoContent();
    }

    private static async Task<Ok<List<ClientPluginInstallationDto>>> ListInstallationsAsync(Guid? clientId,
        string? pluginId, ClientPluginsDbContext db, IAccessControl access, IClientDirectory clients,
        CancellationToken cancellationToken)
    {
        if (clientId is { } cid)
        {
            var client = await clients.GetAsync(cid, cancellationToken) ??
                         throw new DomainException(DomainErrorKind.NotFound, "client_not_found", "客户端不存在。");
            await access.EnsurePermissionAsync(ClientPluginPermissions.Read, client.OrgNodeId, cancellationToken);
        }
        else
        {
            await EnsureAnyAsync(access, ClientPluginPermissions.Read, cancellationToken);
        }

        var query = db.Installations.AsNoTracking();
        if (clientId is { } c)
        {
            query = query.Where(i => i.ClientId == c);
        }

        if (!string.IsNullOrEmpty(pluginId))
        {
            query = query.Where(i => i.PluginId == pluginId);
        }

        var installations = await query.OrderBy(i => i.PluginId).ThenByDescending(i => i.UpdatedAt)
            .Take(2000).ToListAsync(cancellationToken);
        var permission = new PermissionCache(access, clients, ClientPluginPermissions.Read);
        var result = new List<ClientPluginInstallationDto>();
        foreach (var i in installations)
        {
            if (await permission.GetClientAsync(i.ClientId, cancellationToken) is not { } client ||
                !await permission.CanAccessNodeAsync(client.OrgNodeId, cancellationToken))
            {
                continue;
            }

            result.Add(new ClientPluginInstallationDto(i.ClientId, client.DisplayName ?? client.ComputerName,
                client.IsOnline, i.PluginId, i.Version, i.State, i.Message, i.UpdatedAt));
        }

        return TypedResults.Ok(result);
    }

    private static async Task<Accepted> SyncClientAsync(Guid clientId, IAccessControl access,
        IClientDirectory clients, ClientPluginReconciler reconciler, IOperationLogScope operationLog,
        CancellationToken cancellationToken)
    {
        var client = await clients.GetAsync(clientId, cancellationToken) ??
                     throw new DomainException(DomainErrorKind.NotFound, "client_not_found", "客户端不存在。");
        await access.EnsurePermissionAsync(ClientPluginPermissions.Manage, client.OrgNodeId, cancellationToken);
        reconciler.Enqueue(clientId, force: true);
        operationLog.TargetType = "classisland.client";
        operationLog.TargetId = clientId.ToString();
        operationLog.OrgNodeId = client.OrgNodeId;
        operationLog.Summary = $"重新推送客户端插件：{client.DisplayName ?? client.ComputerName ?? client.Cuid.ToString()}";
        return TypedResults.Accepted((string?)null);
    }

    private static async Task<Guid> ResolveTargetNodeAsync(ClientPluginTargetType type, Guid targetId,
        IClientDirectory clients, IOrgDirectory orgs, CancellationToken cancellationToken)
    {
        if (type == ClientPluginTargetType.OrgNode)
        {
            return (await orgs.GetAsync(targetId, cancellationToken))?.Id ??
                   throw new DomainException(DomainErrorKind.Invalid, "org_node_not_found", "组织节点不存在。");
        }

        return (await clients.GetAsync(targetId, cancellationToken))?.OrgNodeId ??
               throw new DomainException(DomainErrorKind.Invalid, "client_not_found", "客户端不存在。");
    }

    private static async Task EnqueueTargetAsync(ClientPluginReconciler reconciler, IClientDirectory clients,
        ClientPluginAssignment assignment, CancellationToken cancellationToken)
    {
        if (assignment.TargetType == ClientPluginTargetType.Client)
        {
            reconciler.Enqueue(assignment.TargetId);
            return;
        }

        foreach (var client in await clients.ListAsync(new ClientSelector([assignment.TargetId], Online: true),
                     cancellationToken))
        {
            reconciler.Enqueue(client.ClientId);
        }
    }

    private static async Task EnsureAnyAsync(IAccessControl access, string permission,
        CancellationToken cancellationToken)
    {
        if ((await access.GetPermittedSubtreesAsync(permission, cancellationToken)).Count == 0)
        {
            throw new DomainException(DomainErrorKind.Forbidden, "access_denied", "没有查看或管理客户端插件的权限。");
        }
    }

    private static async Task<ClientPluginAssignmentDto> ToDtoAsync(ClientPluginAssignment a,
        ClientPluginCatalog catalog, TargetNames names, bool inherited, CancellationToken cancellationToken) =>
        new(a.Id, a.PluginId, catalog.Get(a.PluginId)?.Package.Name, a.TargetType, a.TargetId,
            await names.GetAsync(a.TargetType, a.TargetId, cancellationToken), inherited, a.CreatedAt);

    private sealed class TargetNames(IClientDirectory clients, IOrgDirectory orgs)
    {
        private readonly Dictionary<(ClientPluginTargetType, Guid), string?> _names = [];

        public async Task<string?> GetAsync(ClientPluginTargetType type, Guid id, CancellationToken cancellationToken)
        {
            if (!_names.TryGetValue((type, id), out var name))
            {
                name = type == ClientPluginTargetType.OrgNode
                    ? (await orgs.GetAsync(id, cancellationToken))?.Name
                    : await clients.GetAsync(id, cancellationToken) is { } c
                        ? c.DisplayName ?? c.ComputerName ?? c.Cuid.ToString()
                        : null;
                _names[(type, id)] = name;
            }

            return name;
        }
    }

    private sealed class PermissionCache(IAccessControl access, IClientDirectory clients, string permission)
    {
        private readonly Dictionary<Guid, bool> _nodes = [];
        private readonly Dictionary<Guid, ClientSnapshot?> _clients = [];

        public async Task<ClientSnapshot?> GetClientAsync(Guid clientId, CancellationToken cancellationToken)
        {
            if (!_clients.TryGetValue(clientId, out var client))
            {
                client = await clients.GetAsync(clientId, cancellationToken);
                _clients[clientId] = client;
            }

            return client;
        }

        public async Task<bool> CanAccessNodeAsync(Guid nodeId, CancellationToken cancellationToken)
        {
            if (!_nodes.TryGetValue(nodeId, out var allowed))
            {
                allowed = await access.HasPermissionAsync(permission, nodeId, cancellationToken);
                _nodes[nodeId] = allowed;
            }

            return allowed;
        }

        public async Task<bool> CanAccessTargetAsync(ClientPluginTargetType type, Guid targetId,
            CancellationToken cancellationToken)
        {
            if (type == ClientPluginTargetType.OrgNode)
            {
                return await CanAccessNodeAsync(targetId, cancellationToken);
            }

            return await GetClientAsync(targetId, cancellationToken) is { } client
                ? await CanAccessNodeAsync(client.OrgNodeId, cancellationToken)
                : await access.HasGlobalPermissionAsync(permission, cancellationToken);
        }
    }
}
