using Aglaea.Plugins.ClassIsland.Core;
using Aglaea.Plugins.ClassIsland.Core.ClientPlugins;
using Aglaea.Plugins.ClassIsland.Core.Manifests;
using Aglaea.Plugins.ClassIsland.V3.Grpc;
using Aglaea.Plugins.ClassIsland.V3.Security;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Auditing;
using Aglaea.PluginSdk.Clients;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using System.Text.Json;

namespace Aglaea.Plugins.ClassIsland.V3.Http;

/// <summary>
/// v3 客户端拉取集控清单、数据与插件包的 HTTP 端点，以及管理后台重置客户端密钥的端点。
/// </summary>
/// <remarks>客户端端点都需要在请求头中携带 <c>cuid</c> 与 <c>session</c>，会话无效时返回 401。</remarks>
internal static class V3HttpEndpoints
{
    public static void MapV3HttpEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var client = endpoints.MapGroup(V3Binding.HttpPrefix)
            .AllowAnonymous()
            .ExcludeFromDescription();
        client.MapGet("/manifest", GetManifestAsync);
        client.MapGet("/plugins/{pluginId}/{version}", GetPluginPackage);
        client.MapGet("/{source}", GetSourceAsync);

        endpoints.MapGroup("/api/v1/classisland/v3").WithTags("ClassIsland")
            .MapDelete("/clients/{clientId:guid}/key", ResetKeyAsync)
            .WithName("ResetClassIslandV3ClientKey")
            .WithSummary("重置客户端的 v3 密钥")
            .WithDescription("删除服务器保存的客户端公钥并断开客户端。客户端重装后（密钥变化）需要先重置，才能用新的密钥重新注册。需要在客户端所属节点上拥有 clients.manage。");
    }

    private static async Task<IResult> GetManifestAsync(HttpContext http, IClientDirectory clients,
        V3Connections connections, IClientRegistry registry, ManifestService manifests,
        IOperationLogScope operationLog, CancellationToken cancellationToken)
    {
        operationLog.Suppress();
        if (await AuthenticateAsync(http, connections, registry, clients, cancellationToken) is not { } client)
        {
            return Results.Unauthorized();
        }

        var manifest = await manifests.BuildManifestAsync(client.ClientId, client.OrgNodeId,
            source => $"{{host}}{V3Binding.HttpPrefix}/{source}", cancellationToken);
        return Results.Text(JsonSerializer.Serialize(manifest, ClassIslandJson.Options), "application/json");
    }

    private static async Task<IResult> GetSourceAsync(string source, HttpContext http, IClientDirectory clients,
        V3Connections connections, IClientRegistry registry, ManifestService manifests,
        IOperationLogScope operationLog, CancellationToken cancellationToken)
    {
        operationLog.Suppress();
        if (await AuthenticateAsync(http, connections, registry, clients, cancellationToken) is not { } client)
        {
            return Results.Unauthorized();
        }

        if (!ManifestSources.IsKnown(source))
        {
            return Results.NotFound();
        }

        var content = await manifests.GetSourceContentAsync(client.ClientId, client.OrgNodeId, source,
            cancellationToken);
        return content == null ? Results.NotFound() : Results.Text(content, "application/json");
    }

    private static async Task<IResult> GetPluginPackage(string pluginId, string version, HttpContext http,
        IClientDirectory clients, V3Connections connections, IClientRegistry registry, IOperationLogScope operationLog,
        IServiceProvider services, CancellationToken cancellationToken)
    {
        operationLog.Suppress();
        if (await AuthenticateAsync(http, connections, registry, clients, cancellationToken) is null)
        {
            return Results.Unauthorized();
        }

        var source = services.GetService(typeof(IClientPluginPackageSource)) as IClientPluginPackageSource;
        var stream = source?.OpenRead(pluginId, version);
        return stream == null
            ? Results.NotFound()
            : Results.Stream(stream, "application/zip", $"{pluginId}-{version}.cipx");
    }

    private static async Task<Results<NoContent, NotFound>> ResetKeyAsync(Guid clientId, IClientDirectory clients,
        V3ClientKeys keys, IAccessControl access, V3Connections connections, CancellationToken cancellationToken)
    {
        var client = await clients.GetAsync(clientId, cancellationToken);
        if (client == null)
        {
            return TypedResults.NotFound();
        }

        await access.EnsurePermissionAsync("clients.manage", client.OrgNodeId, cancellationToken);
        await keys.DeleteAsync(client.Cuid, cancellationToken);
        // 断开当前连接：客户端重新建立会话时会因为没有密钥而被要求重新注册。
        connections.Disconnect(client.Cuid);
        return TypedResults.NoContent();
    }

    private static async Task<ClientSnapshot?> AuthenticateAsync(HttpContext http, V3Connections connections,
        IClientRegistry registry, IClientDirectory clients, CancellationToken cancellationToken)
    {
        var headers = http.Request.Headers;
        if (!Guid.TryParse(headers["cuid"].ToString(), out var cuid) ||
            !Guid.TryParse(headers["session"].ToString(), out var sessionId) ||
            connections.GetSession(cuid, sessionId) is null ||
            !registry.Heartbeat(sessionId))
        {
            return null;
        }

        return await clients.GetByCuidAsync(cuid, cancellationToken) is
            { ApprovalState: ClientApprovalState.Approved } client
            ? client
            : null;
    }
}
