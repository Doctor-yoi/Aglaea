using Aglaea.Plugins.ClassIsland.Diagnostics.Api;
using Aglaea.Plugins.ClassIsland.Diagnostics.Data;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Data;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Aglaea.Plugins.ClassIsland.Diagnostics;

/// <summary>
/// ClassIsland 客户端诊断插件：拉取客户端配置与日志并保存快照。
/// </summary>
public sealed class ClassIslandDiagnosticsPlugin : AglaeaPlugin
{
    /// <summary>
    /// 插件 ID。
    /// </summary>
    public const string PluginId = "aglaea.classisland.diagnostics";

    /// <inheritdoc />
    public override void Initialize(IPluginContext context, IServiceCollection services)
    {
        services.AddPluginDbContext<DiagnosticsDbContext>(context);
    }

    /// <inheritdoc />
    public override void MapEndpoints(IEndpointRouteBuilder endpoints) => endpoints.MapDiagnosticsEndpoints();
}
