using Aglaea.Plugins.ClassIsland.Core.Configs;
using Aglaea.Plugins.ClassIsland.Core.Data;
using Aglaea.Plugins.ClassIsland.Core.Manifests;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Data;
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
    }
}
