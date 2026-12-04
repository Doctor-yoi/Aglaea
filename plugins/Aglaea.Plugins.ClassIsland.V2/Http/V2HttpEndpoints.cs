using System.Text.Json;
using Aglaea.Plugins.ClassIsland.Core;
using Aglaea.Plugins.ClassIsland.Core.Manifests;
using Aglaea.PluginSdk.Auditing;
using Aglaea.PluginSdk.Clients;
using ClassIsland.Shared.Enums;
using ClassIsland.Shared.Models.Management;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Aglaea.Plugins.ClassIsland.V2.Http;

/// <summary>
/// v2 客户端拉取集控清单与数据的 HTTP 端点。
/// </summary>
/// <remarks>
/// v2 协议的 HTTP 请求不带任何凭据，只以 URL 中的客户端 ID 识别客户端。只有已批准的客户端能获得数据。
/// </remarks>
internal static class V2HttpEndpoints
{
    public static void MapV2HttpEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var client = endpoints.MapGroup("/api/v1/client/{cuid:guid}")
            .AllowAnonymous()
            .ExcludeFromDescription();
        client.MapGet("/manifest", GetManifestAsync);
        client.MapGet("/{source}", GetSourceAsync);
    }

    private static async Task<IResult> GetManifestAsync(Guid cuid, IClientDirectory clients,
        ManifestService manifests, IOperationLogScope operationLog, CancellationToken cancellationToken)
    {
        operationLog.Suppress();
        var client = await clients.GetByCuidAsync(cuid, cancellationToken);
        if (client is not { BindingId: V2Binding.BindingId } || client.ApprovalState == ClientApprovalState.Rejected)
        {
            return Results.NotFound();
        }

        ManagementManifest manifest;
        if (client.ApprovalState == ClientApprovalState.Approved)
        {
            manifest = await manifests.BuildManifestAsync(client.ClientId, client.OrgNodeId,
                source => $"{{host}}/api/v1/client/{{cuid}}/{source}", cancellationToken);
        }
        else
        {
            // 等待审批的客户端只能看到组织名称，以便完成加入流程；审批通过后在下次重载时获得数据。
            manifest = new ManagementManifest
            {
                ServerKind = ManagementServerKind.ManagementServer,
                OrganizationName = (await manifests.GetSettingsAsync(cancellationToken)).OrganizationName,
                CoreVersion = ManifestService.CoreVersion,
            };
        }

        return Results.Text(JsonSerializer.Serialize(manifest, ClassIslandJson.Options), "application/json");
    }

    private static async Task<IResult> GetSourceAsync(Guid cuid, string source, IClientDirectory clients,
        ManifestService manifests, IOperationLogScope operationLog, CancellationToken cancellationToken)
    {
        operationLog.Suppress();
        if (!ManifestSources.IsKnown(source))
        {
            return Results.NotFound();
        }

        var client = await clients.GetByCuidAsync(cuid, cancellationToken);
        if (client is not { BindingId: V2Binding.BindingId, ApprovalState: ClientApprovalState.Approved })
        {
            return Results.NotFound();
        }

        var content = await manifests.GetSourceContentAsync(client.ClientId, client.OrgNodeId, source,
            cancellationToken);
        return content == null ? Results.NotFound() : Results.Text(content, "application/json");
    }
}
