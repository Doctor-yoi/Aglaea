using System.Text.Json.Serialization;
using Aglaea.PluginSdk.Clients;
using Aglaea.PluginSdk.Realtime;
using Aglaea.Server.Realtime;

namespace Aglaea.Server.Hosting;

/// <summary>
/// 将实时推送接入 ASP.NET 宿主。
/// </summary>
public static class RealtimeHostingExtensions
{
    /// <summary>
    /// 实时连接的路径。
    /// </summary>
    public const string HubPath = "/api/v1/realtime";

    /// <summary>
    /// 注册 SignalR 与实时推送服务。
    /// </summary>
    public static void AddAglaeaRealtime(this IHostApplicationBuilder builder)
    {
        var services = builder.Services;
        services.AddSignalR()
            .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        services.AddSingleton<RealtimeConnections>();
        services.AddSingleton<IRealtimeNotifier, RealtimeNotifier>();
        services.AddSingleton<IClientEventListener, ClientEventRealtimeForwarder>();
        services.AddSingleton<RealtimeConnectionValidator>();
        services.AddHostedService(sp => sp.GetRequiredService<RealtimeConnectionValidator>());
    }

    /// <summary>
    /// 映射实时连接端点。连接需要登录。
    /// </summary>
    public static void MapAglaeaRealtime(this IEndpointRouteBuilder app) =>
        app.MapHub<RealtimeHub>(HubPath).RequireAuthorization();
}
