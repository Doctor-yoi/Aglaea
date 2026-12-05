using Aglaea.Plugins.ClassIsland.Notifications.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aglaea.Plugins.ClassIsland.Notifications;

/// <summary>
/// 按时发送定时通知。
/// </summary>
internal sealed class NotificationScheduler(
    IServiceScopeFactory scopes,
    TimeProvider time,
    ILogger<NotificationScheduler> logger) : BackgroundService
{
    /// <summary>
    /// 检查间隔。
    /// </summary>
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);

    /// <summary>
    /// 超过这个时间仍未发送（如服务器停机期间）的通知不再补发。
    /// </summary>
    public static readonly TimeSpan MissedThreshold = TimeSpan.FromMinutes(10);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval, time);
        do
        {
            try
            {
                await RunDueAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "发送定时通知失败。");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>
    /// 发送所有到期的定时通知。
    /// </summary>
    public async Task RunDueAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
        var now = time.GetUtcNow();
        var due = await db.Schedules.AsNoTracking()
            .Where(s => s.IsEnabled && s.NextRunAt != null && s.NextRunAt <= now)
            .OrderBy(s => s.NextRunAt)
            .ToListAsync(cancellationToken);

        foreach (var schedule in due)
        {
            var scheduledAt = schedule.NextRunAt!.Value;
            DateTimeOffset? next;
            try
            {
                next = NotificationScheduleCalculator.Next(schedule, now);
            }
            catch (TimeZoneNotFoundException)
            {
                logger.LogWarning("定时通知 {Name}（{Id}）的时区 {TimeZone} 不存在，已停止发送。",
                    schedule.Name, schedule.Id, schedule.TimeZone);
                next = null;
            }

            // 只有成功推进下次发送时间的实例才发送，避免重复发送。
            var claimed = await db.Schedules
                .Where(s => s.Id == schedule.Id && s.NextRunAt == scheduledAt)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.NextRunAt, next)
                    .SetProperty(x => x.LastRunAt, now), cancellationToken);
            if (claimed == 0)
            {
                continue;
            }

            if (now - scheduledAt > MissedThreshold)
            {
                logger.LogInformation("定时通知 {Name}（{Id}）原定于 {ScheduledAt} 发送，已错过，不再补发。",
                    schedule.Name, schedule.Id, scheduledAt);
                continue;
            }

            var dispatcher = scope.ServiceProvider.GetRequiredService<NotificationDispatcher>();
            var record = await dispatcher.DispatchAsync(schedule.Content, schedule.OrgNodeIds, schedule.ClientIds,
                null, schedule, cancellationToken);
            logger.LogInformation("已发送定时通知 {Name}（{Id}），{Sent}/{Total} 台已送达。", schedule.Name, schedule.Id,
                record.Deliveries.Count(d => d.Status == NotificationDeliveryStatus.Sent), record.Deliveries.Count);
        }
    }
}
