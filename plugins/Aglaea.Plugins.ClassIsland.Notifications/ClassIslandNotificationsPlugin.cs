using Aglaea.Plugins.ClassIsland.Notifications.Api;
using Aglaea.Plugins.ClassIsland.Notifications.Data;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Data;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Aglaea.Plugins.ClassIsland.Notifications;

/// <summary>
/// ClassIsland 集控通知插件：即时通知与定时、每周重复的通知。
/// </summary>
public sealed class ClassIslandNotificationsPlugin : AglaeaPlugin
{
    /// <summary>
    /// 插件 ID。
    /// </summary>
    public const string PluginId = "aglaea.classisland.notifications";

    /// <inheritdoc />
    public override void Initialize(IPluginContext context, IServiceCollection services)
    {
        services.AddPluginDbContext<NotificationsDbContext>(context);
        services.AddScoped<NotificationDispatcher>();
        services.AddScoped<NotificationAccess>();
        services.AddSingleton<NotificationScheduler>();
        services.AddHostedService(sp => sp.GetRequiredService<NotificationScheduler>());
    }

    /// <inheritdoc />
    public override void MapEndpoints(IEndpointRouteBuilder endpoints) => endpoints.MapNotificationEndpoints();
}
