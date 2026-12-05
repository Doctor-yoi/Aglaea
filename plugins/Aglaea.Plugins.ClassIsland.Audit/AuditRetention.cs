using Aglaea.Plugins.ClassIsland.Audit.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aglaea.Plugins.ClassIsland.Audit;

/// <summary>
/// 定期删除过期的审计事件。
/// </summary>
internal sealed class AuditRetention(IServiceScopeFactory scopeFactory, TimeProvider time,
    ILogger<AuditRetention> logger) : BackgroundService
{
    /// <summary>
    /// 审计事件的保留时间。
    /// </summary>
    public static readonly TimeSpan RetentionPeriod = TimeSpan.FromDays(365);

    private static readonly TimeSpan Interval = TimeSpan.FromHours(6);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, time);
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
                var cutoff = time.GetUtcNow() - RetentionPeriod;
                var deleted = await db.Records.Where(r => r.ReceivedAt < cutoff).ExecuteDeleteAsync(stoppingToken);
                if (deleted > 0)
                {
                    logger.LogInformation("已删除 {Count} 条过期的客户端审计事件", deleted);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "清理过期的客户端审计事件失败");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
