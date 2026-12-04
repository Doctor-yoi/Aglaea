using Aglaea.Plugins.ClassIsland.Core.Api;
using Aglaea.Plugins.ClassIsland.Core.Commands;
using Aglaea.Plugins.ClassIsland.Core.Configs;
using Aglaea.Plugins.ClassIsland.Core.Data;
using Aglaea.Plugins.ClassIsland.Core.Manifests;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Clients;
using Aglaea.PluginSdk.Data;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Aglaea.Plugins.ClassIsland.Core;

/// <summary>
/// ClassIsland 集控核心插件。
/// </summary>
public sealed class ClassIslandCorePlugin : AglaeaPlugin
{
    /// <summary>
    /// 插件 ID。
    /// </summary>
    public const string PluginId = "aglaea.classisland.core";

    /// <inheritdoc />
    public override void Initialize(IPluginContext context, IServiceCollection services)
    {
        services.AddPluginDbContext<ClassIslandCoreDbContext>(context);
        services.AddScoped<EffectiveConfigService>();
        services.AddScoped<ManifestService>();
        services.AddScoped<ConfigObjectService>();
        services.AddScoped<ClassIslandCommandSender>();
        services.AddSingleton<ClientConfigRequests>();
        services.AddSingleton<ManifestRefreshQueue>();
        services.AddSingleton<IClientEventListener>(sp => sp.GetRequiredService<ManifestRefreshQueue>());
        services.AddHostedService(sp => sp.GetRequiredService<ManifestRefreshQueue>());
    }

    /// <inheritdoc />
    public override void MapEndpoints(IEndpointRouteBuilder endpoints) => endpoints.MapCoreEndpoints();
}
