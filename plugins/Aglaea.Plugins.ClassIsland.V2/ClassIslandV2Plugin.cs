using Aglaea.Plugins.ClassIsland.Core.Commands;
using Aglaea.Plugins.ClassIsland.V2.Grpc;
using Aglaea.Plugins.ClassIsland.V2.Http;
using Aglaea.Plugins.ClassIsland.V2.Security;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Clients;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Aglaea.Plugins.ClassIsland.V2;

/// <summary>
/// ClassIsland Cyrene_MSP v2 兼容绑定插件。
/// </summary>
/// <remarks>
/// gRPC 需要 HTTP/2。不使用 TLS 时，Kestrel 需要单独配置一个只启用 HTTP/2 的端点供客户端的 gRPC 连接使用，
/// 例如 <c>Kestrel:Endpoints:Grpc:Url=http://+:20722</c> 与 <c>Kestrel:Endpoints:Grpc:Protocols=Http2</c>。
/// </remarks>
public sealed class ClassIslandV2Plugin : AglaeaPlugin
{
    /// <summary>
    /// 插件 ID。
    /// </summary>
    public const string PluginId = "aglaea.classisland.v2";

    /// <inheritdoc />
    public override void Initialize(IPluginContext context, IServiceCollection services)
    {
        services.AddSingleton<V2ServerKey>();
        services.AddSingleton<V2PendingHandshakes>();
        services.AddSingleton<V2Connections>();
        services.AddSingleton<IClassIslandCommandChannel>(sp => sp.GetRequiredService<V2Connections>());
        services.AddSingleton<IClientEventListener>(sp => sp.GetRequiredService<V2Connections>());
        services.AddScoped<V2SessionInterceptor>();

        services.AddGrpc()
            .AddServiceOptions<ClientCommandDeliverService>(o => o.Interceptors.Add<V2SessionInterceptor>())
            .AddServiceOptions<AuditService>(o => o.Interceptors.Add<V2SessionInterceptor>())
            .AddServiceOptions<ConfigUploadService>(o => o.Interceptors.Add<V2SessionInterceptor>());
    }

    /// <inheritdoc />
    public override void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        // gRPC 服务自行认证客户端，不使用管理后台登录。
        endpoints.MapGrpcService<ClientRegisterService>().AllowAnonymous();
        endpoints.MapGrpcService<HandshakeService>().AllowAnonymous();
        endpoints.MapGrpcService<ClientCommandDeliverService>().AllowAnonymous();
        endpoints.MapGrpcService<AuditService>().AllowAnonymous();
        endpoints.MapGrpcService<ConfigUploadService>().AllowAnonymous();
        endpoints.MapV2HttpEndpoints();
    }
}
