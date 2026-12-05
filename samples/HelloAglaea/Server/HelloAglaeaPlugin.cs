using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Clients;
using Aglaea.PluginSdk.Organization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Aglaea.Samples.HelloAglaea;

/// <summary>
/// 示例插件：提供一个接口，返回问候语、服务器时间与当前用户可见的在线客户端数量。
/// </summary>
public sealed class HelloAglaeaPlugin : AglaeaPlugin
{
    /// <summary>
    /// 插件 ID，与 manifest.yml 一致。
    /// </summary>
    public const string PluginId = "aglaea.samples.hello";

    /// <summary>
    /// 权限点，在 manifest.yml 中声明。
    /// </summary>
    public const string UsePermission = "samples.hello.use";

    private IPluginContext? _context;

    /// <inheritdoc />
    public override void Initialize(IPluginContext context, IServiceCollection services)
    {
        _context = context;
    }

    /// <inheritdoc />
    public override void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/api/v1/samples/hello").WithTags("Samples")
            .MapGet("", GetAsync).WithName("GetSampleHello").WithSummary("示例接口");
    }

    private async Task<Ok<HelloDto>> GetAsync(string? name, IAccessControl access, IClientDirectory clients,
        IOrgDirectory org, TimeProvider time, CancellationToken cancellationToken)
    {
        var roots = await access.GetPermittedSubtreesAsync(UsePermission, cancellationToken);
        if (roots.Count == 0)
        {
            throw new DomainException(DomainErrorKind.Forbidden, "access_denied", "没有使用示例插件的权限。");
        }

        var online = await clients.ListAsync(new ClientSelector(roots, Online: true), cancellationToken);
        var greeting = string.IsNullOrWhiteSpace(name) ? "你好，Aglaea！" : $"你好，{name.Trim()}！";
        return TypedResults.Ok(new HelloDto(greeting, time.GetUtcNow(), online.Count, _context?.Manifest.Version ?? ""));
    }
}

/// <summary>
/// 示例接口的返回值。
/// </summary>
public record HelloDto(string Message, DateTimeOffset ServerTime, int OnlineClients, string PluginVersion);
