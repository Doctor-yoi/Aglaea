using Aglaea.Plugins.ClassIsland.ClientPlugins.Api;
using Aglaea.Plugins.ClassIsland.ClientPlugins.Data;
using Aglaea.Plugins.ClassIsland.Core.ClientPlugins;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Clients;
using Aglaea.PluginSdk.Data;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Aglaea.Plugins.ClassIsland.ClientPlugins;

/// <summary>
/// ClassIsland 客户端插件管理插件：把服务端插件内嵌的客户端插件分配给节点或客户端，签名后下发安装。
/// </summary>
public sealed class ClassIslandClientPluginsPlugin : AglaeaPlugin
{
    /// <summary>
    /// 插件 ID。
    /// </summary>
    public const string PluginId = "aglaea.classisland.clientplugins";

    /// <inheritdoc />
    public override void Initialize(IPluginContext context, IServiceCollection services)
    {
        services.AddPluginDbContext<ClientPluginsDbContext>(context);
        services.AddSingleton<ClientPluginCatalog>();
        services.AddSingleton<IClientPluginPackageSource>(sp => sp.GetRequiredService<ClientPluginCatalog>());
        services.AddSingleton<ClientPluginReconciler>();
        services.AddSingleton<IClientEventListener>(sp => sp.GetRequiredService<ClientPluginReconciler>());
        services.AddHostedService(sp => sp.GetRequiredService<ClientPluginReconciler>());
        services.AddScoped<IClientPluginResultSink, ClientPluginResultSink>();
    }

    /// <inheritdoc />
    public override void MapEndpoints(IEndpointRouteBuilder endpoints) => endpoints.MapClientPluginEndpoints();
}
