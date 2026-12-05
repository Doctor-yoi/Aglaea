using Aglaea.PluginSdk;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Aglaea.Plugins.ClassIsland.Settings;

/// <summary>
/// ClassIsland 默认设置插件。默认设置作为核心插件的配置对象保存，本插件只提供编辑页面。
/// </summary>
public sealed class ClassIslandSettingsPlugin : AglaeaPlugin
{
    /// <summary>
    /// 插件 ID。
    /// </summary>
    public const string PluginId = "aglaea.classisland.settings";

    /// <inheritdoc />
    public override void Initialize(IPluginContext context, IServiceCollection services)
    {
    }

    /// <inheritdoc />
    public override void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
    }
}
