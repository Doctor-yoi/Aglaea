using Aglaea.Plugins.ClassIsland.Audit.Api;
using Aglaea.Plugins.ClassIsland.Audit.Data;
using Aglaea.Plugins.ClassIsland.Core.Commands;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Data;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Aglaea.Plugins.ClassIsland.Audit;

/// <summary>
/// ClassIsland 客户端审计插件：保存客户端上报的审计事件并提供查询。
/// </summary>
public sealed class ClassIslandAuditPlugin : AglaeaPlugin
{
    /// <summary>
    /// 插件 ID。
    /// </summary>
    public const string PluginId = "aglaea.classisland.audit";

    /// <inheritdoc />
    public override void Initialize(IPluginContext context, IServiceCollection services)
    {
        services.AddPluginDbContext<AuditDbContext>(context);
        services.AddScoped<IClassIslandAuditSink, AuditSink>();
        services.AddHostedService<AuditRetention>();
    }

    /// <inheritdoc />
    public override void MapEndpoints(IEndpointRouteBuilder endpoints) => endpoints.MapAuditEndpoints();
}
