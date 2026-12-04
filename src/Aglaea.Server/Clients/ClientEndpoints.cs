using Aglaea.Kernel.Access;
using Aglaea.Kernel.Clients;
using Aglaea.Kernel.Organization;
using Aglaea.PluginSdk.Clients;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Aglaea.Server.Clients;

/// <summary>
/// 客户端管理端点。
/// </summary>
/// <remarks>
/// 查看客户端需要在其所属节点上拥有查看客户端的权限；修改、审批、删除需要管理客户端的权限。
/// 移动、合并会改变客户端的归属，需要在涉及的每个节点上都拥有管理客户端的权限。
/// </remarks>
public static class ClientEndpoints
{
    public static void MapClientEndpoints(this IEndpointRouteBuilder api)
    {
        var clients = api.MapGroup("/clients").WithTags("Clients");
        clients.MapGet("/", ListClientsAsync).WithName("ListClients")
            .WithSummary("查询客户端").WithDescription("只返回当前用户有权查看的客户端。");
        clients.MapGet("/{id:guid}", GetClientAsync).WithName("GetClient").WithSummary("获取客户端详情");
        clients.MapGet("/{id:guid}/capabilities", GetCapabilitiesAsync).WithName("GetClientCapabilities")
            .WithSummary("获取客户端能力").WithDescription("前端据此决定显示哪些功能。");
        clients.MapGet("/{id:guid}/duplicates", GetDuplicatesAsync).WithName("GetClientDuplicates")
            .WithSummary("获取疑似重复的客户端").WithDescription("返回硬件指纹相同的其它客户端中当前用户有权查看的部分。");
        clients.MapPut("/{id:guid}", UpdateClientAsync).WithName("UpdateClient").WithSummary("修改客户端");
        clients.MapPost("/{id:guid}/approve", ApproveClientAsync).WithName("ApproveClient").WithSummary("批准客户端");
        clients.MapPost("/{id:guid}/reject", RejectClientAsync).WithName("RejectClient")
            .WithSummary("拒绝客户端").WithDescription("在线的客户端会被断开。");
        clients.MapPost("/{id:guid}/move", MoveClientAsync).WithName("MoveClient").WithSummary("移动客户端");
        clients.MapPost("/{id:guid}/merge", MergeClientAsync).WithName("MergeClient")
            .WithSummary("合并客户端")
            .WithDescription("将另一个客户端（通常是重装前的旧记录）合并到此客户端：继承其节点、显示名称、备注与审批状态，并删除被合并的客户端。");
        clients.MapDelete("/{id:guid}", DeleteClientAsync).WithName("DeleteClient")
            .WithSummary("删除客户端").WithDescription("在线的客户端会被断开。客户端重新注册后会作为新客户端出现。");

        api.MapGet("/org/nodes/{id:guid}/client-summary", GetNodeSummaryAsync).WithTags("Clients")
            .WithName("GetOrgNodeClientSummary").WithSummary("获取节点的客户端统计")
            .WithDescription("统计节点及其后代节点中的客户端数量、在线数与能力覆盖情况。");
    }

    private static async Task<Ok<ClientPageDto>> ListClientsAsync([AsParameters] ClientListQuery query,
        ClientService clients, ClientSessionTracker sessions, AccessControl access,
        CancellationToken cancellationToken)
    {
        var userAccess = await access.GetAccessAsync(cancellationToken);
        var permittedPaths = userAccess.PermittedSubtrees(KernelPermissions.ClientsRead)?
            .Select(s => s.NodePath).ToList();
        var page = await clients.QueryAsync(new ClientQuery(
            permittedPaths,
            query.OrgNodeId,
            query.IncludeDescendants ?? true,
            query.Search,
            query.ApprovalState,
            query.Online,
            query.Capability,
            query.Offset ?? 0,
            query.Limit ?? 50), cancellationToken);
        var duplicated = await clients.FindDuplicatedFingerprintsAsync(
            page.Items.Select(c => c.HardwareFingerprint), cancellationToken);
        return TypedResults.Ok(new ClientPageDto(
            page.Items.Select(c => ToDto(c, sessions, duplicated)).ToList(),
            page.Total));
    }

    private static async Task<Ok<ClientDetailDto>> GetClientAsync(Guid id, ClientService clients,
        ClientSessionTracker sessions, AccessControl access, CancellationToken cancellationToken)
    {
        var client = await GetReadableAsync(id, clients, access, cancellationToken);
        var duplicated = await clients.FindDuplicatedFingerprintsAsync([client.HardwareFingerprint],
            cancellationToken);
        return TypedResults.Ok(new ClientDetailDto(
            ToDto(client, sessions, duplicated),
            client.Info,
            client.Capabilities,
            client.EnrollmentCodeId,
            sessions.GetByCuid(client.Cuid)?.OpenedAt));
    }

    private static async Task<Ok<ClientCapabilitiesDto>> GetCapabilitiesAsync(Guid id, ClientService clients,
        ClientSessionTracker sessions, AccessControl access, CancellationToken cancellationToken)
    {
        var client = await GetReadableAsync(id, clients, access, cancellationToken);
        return TypedResults.Ok(new ClientCapabilitiesDto(client.Id, sessions.IsOnline(client.Cuid),
            client.Capabilities));
    }

    private static async Task<Ok<List<ClientDto>>> GetDuplicatesAsync(Guid id, ClientService clients,
        ClientSessionTracker sessions, AccessControl access, CancellationToken cancellationToken)
    {
        await GetReadableAsync(id, clients, access, cancellationToken);
        var result = new List<ClientDto>();
        foreach (var duplicate in await clients.GetSuspectedDuplicatesAsync(id, cancellationToken))
        {
            if (await access.HasPermissionAsync(KernelPermissions.ClientsRead, duplicate.OrgNodeId,
                    cancellationToken))
            {
                result.Add(ClientDto.From(duplicate, sessions.IsOnline(duplicate.Cuid), true));
            }
        }

        return TypedResults.Ok(result);
    }

    private static async Task<Ok<ClientDto>> UpdateClientAsync(Guid id, UpdateClientRequest request,
        ClientService clients, ClientSessionTracker sessions, AccessControl access,
        CancellationToken cancellationToken)
    {
        await EnsureManageableAsync(id, clients, access, cancellationToken);
        var client = await clients.UpdateAsync(id, request.DisplayName, request.Note, cancellationToken);
        return TypedResults.Ok(await ToDtoAsync(client, clients, sessions, cancellationToken));
    }

    private static Task<Ok<ClientDto>> ApproveClientAsync(Guid id, ClientService clients,
        ClientSessionTracker sessions, AccessControl access, CancellationToken cancellationToken) =>
        SetApprovalStateAsync(id, ClientApprovalState.Approved, clients, sessions, access, cancellationToken);

    private static Task<Ok<ClientDto>> RejectClientAsync(Guid id, ClientService clients,
        ClientSessionTracker sessions, AccessControl access, CancellationToken cancellationToken) =>
        SetApprovalStateAsync(id, ClientApprovalState.Rejected, clients, sessions, access, cancellationToken);

    private static async Task<Ok<ClientDto>> SetApprovalStateAsync(Guid id, ClientApprovalState state,
        ClientService clients, ClientSessionTracker sessions, AccessControl access,
        CancellationToken cancellationToken)
    {
        await EnsureManageableAsync(id, clients, access, cancellationToken);
        var client = await clients.SetApprovalStateAsync(id, state, cancellationToken);
        return TypedResults.Ok(await ToDtoAsync(client, clients, sessions, cancellationToken));
    }

    private static async Task<Ok<ClientDto>> MoveClientAsync(Guid id, MoveClientRequest request,
        ClientService clients, ClientSessionTracker sessions, AccessControl access,
        CancellationToken cancellationToken)
    {
        await EnsureManageableAsync(id, clients, access, cancellationToken);
        await access.EnsurePermissionAsync(KernelPermissions.ClientsManage, request.OrgNodeId, cancellationToken);
        var client = await clients.MoveAsync(id, request.OrgNodeId, cancellationToken);
        return TypedResults.Ok(await ToDtoAsync(client, clients, sessions, cancellationToken));
    }

    private static async Task<Ok<ClientDto>> MergeClientAsync(Guid id, MergeClientRequest request,
        ClientService clients, ClientSessionTracker sessions, AccessControl access,
        CancellationToken cancellationToken)
    {
        await EnsureManageableAsync(id, clients, access, cancellationToken);
        await EnsureManageableAsync(request.SourceClientId, clients, access, cancellationToken);
        var client = await clients.MergeAsync(request.SourceClientId, id, cancellationToken);
        return TypedResults.Ok(await ToDtoAsync(client, clients, sessions, cancellationToken));
    }

    private static async Task<NoContent> DeleteClientAsync(Guid id, ClientService clients, AccessControl access,
        CancellationToken cancellationToken)
    {
        await EnsureManageableAsync(id, clients, access, cancellationToken);
        await clients.DeleteAsync(id, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<ClientSummaryDto>> GetNodeSummaryAsync(Guid id, ClientService clients,
        OrgService orgService, AccessControl access, CancellationToken cancellationToken)
    {
        await access.EnsurePermissionAsync(KernelPermissions.ClientsRead, id, cancellationToken);
        var nodeIds = await orgService.GetSubtreeIdsAsync(id, cancellationToken);
        return TypedResults.Ok(ClientSummaryDto.From(await clients.GetSummaryAsync(nodeIds, cancellationToken)));
    }

    private static async Task<Client> GetReadableAsync(Guid id, ClientService clients, AccessControl access,
        CancellationToken cancellationToken)
    {
        var client = await clients.GetAsync(id, cancellationToken);
        await access.EnsurePermissionAsync(KernelPermissions.ClientsRead, client.OrgNodeId, cancellationToken);
        return client;
    }

    private static async Task EnsureManageableAsync(Guid id, ClientService clients, AccessControl access,
        CancellationToken cancellationToken)
    {
        var client = await clients.GetAsync(id, cancellationToken);
        await access.EnsurePermissionAsync(KernelPermissions.ClientsManage, client.OrgNodeId, cancellationToken);
    }

    private static async Task<ClientDto> ToDtoAsync(Client client, ClientService clients,
        ClientSessionTracker sessions, CancellationToken cancellationToken) =>
        ToDto(client, sessions,
            await clients.FindDuplicatedFingerprintsAsync([client.HardwareFingerprint], cancellationToken));

    private static ClientDto ToDto(Client client, ClientSessionTracker sessions, IReadOnlySet<string> duplicated) =>
        ClientDto.From(client, sessions.IsOnline(client.Cuid),
            client.HardwareFingerprint != null && duplicated.Contains(client.HardwareFingerprint));
}
