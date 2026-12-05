using Aglaea.Plugins.ClassIsland.Core.ClientPlugins;
using Aglaea.Plugins.ClassIsland.Core.Commands;
using Aglaea.Plugins.ClassIsland.V3.Grpc;
using Aglaea.Plugins.ClassIsland.V3.Http;
using Aglaea.Plugins.ClassIsland.V3.Security;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Clients;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Aglaea.Plugins.ClassIsland.V3;

/// <summary>
/// ClassIsland v3 协议原生绑定插件。说明见 doc/protocol/v3.md。
/// </summary>
/// <remarks>与 v2 绑定共用 gRPC 端点（不使用 TLS 时为只启用 HTTP/2 的独立端点）。</remarks>
public sealed class ClassIslandV3Plugin : AglaeaPlugin
{
    /// <summary>
    /// 插件 ID。
    /// </summary>
    public const string PluginId = "aglaea.classisland.v3";

    /// <inheritdoc />
    public override void Initialize(IPluginContext context, IServiceCollection services)
    {
        services.AddSingleton<V3ServerKey>();
        services.AddScoped<V3ClientKeys>();
        services.AddSingleton<V3Connections>();
        services.AddSingleton<IClassIslandCommandChannel>(sp => sp.GetRequiredService<V3Connections>());
        services.AddSingleton<IClientPluginDelivery>(sp => sp.GetRequiredService<V3Connections>());
        services.AddSingleton<IClientEventListener>(sp => sp.GetRequiredService<V3Connections>());
        services.AddGrpc();
    }

    /// <inheritdoc />
    public override void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        // gRPC 服务自行认证客户端，不使用管理后台登录。
        endpoints.MapGrpcService<ManagementV3Service>().AllowAnonymous();
        endpoints.MapV3HttpEndpoints();
    }
}
