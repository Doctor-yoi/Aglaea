using Aglaea.PluginSdk;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Aglaea.Plugins.ClassIsland.Profiles;

/// <summary>
/// ClassIsland 档案插件。档案项作为核心插件的配置对象保存，本插件只提供编辑与导入页面。
/// </summary>
public sealed class ClassIslandProfilesPlugin : AglaeaPlugin
{
    /// <summary>
    /// 插件 ID。
    /// </summary>
    public const string PluginId = "aglaea.classisland.profiles";

    /// <inheritdoc />
    public override void Initialize(IPluginContext context, IServiceCollection services)
    {
    }

    /// <inheritdoc />
    public override void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
    }
}
