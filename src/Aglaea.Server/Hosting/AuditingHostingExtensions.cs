using Aglaea.PluginSdk.Auditing;
using Aglaea.Server.Auditing;

namespace Aglaea.Server.Hosting;

/// <summary>
/// 将操作日志接入 ASP.NET 宿主。
/// </summary>
public static class AuditingHostingExtensions
{
    /// <summary>
    /// 注册操作日志服务。
    /// </summary>
    public static void AddAglaeaOperationLog(this IHostApplicationBuilder builder)
    {
        builder.Services.AddScoped<OperationLogScope>();
        builder.Services.AddScoped<IOperationLogScope>(sp => sp.GetRequiredService<OperationLogScope>());
    }

    /// <summary>
    /// 记录写操作。应位于认证与授权中间件之后。
    /// </summary>
    public static void UseAglaeaOperationLog(this IApplicationBuilder app) =>
        app.UseMiddleware<OperationLogMiddleware>();
}
