using Aglaea.Plugins.ClassIsland.Notifications.Data;

namespace Aglaea.Plugins.ClassIsland.Notifications;

/// <summary>
/// 计算定时通知的下次发送时间。
/// </summary>
internal static class NotificationScheduleCalculator
{
    /// <summary>
    /// 计算 <paramref name="after"/> 之后（不含）的下次发送时间，不再发送时返回 null。
    /// </summary>
    /// <exception cref="TimeZoneNotFoundException">时区不存在。</exception>
    public static DateTimeOffset? Next(NotificationSchedule schedule, DateTimeOffset after)
    {
        switch (schedule.Recurrence)
        {
            case NotificationRecurrence.Once:
                return schedule.RunAt is { } runAt && runAt > after ? runAt.ToUniversalTime() : null;
            case NotificationRecurrence.Weekly:
                if (schedule.TimeOfDay is not { } timeOfDay || schedule.DaysOfWeek.Count == 0)
                {
                    return null;
                }

                var zone = TimeZoneInfo.FindSystemTimeZoneById(schedule.TimeZone);
                var localDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(after, zone).DateTime);
                // 当天的时刻可能已过，最多看到下周同一天。
                for (var day = 0; day <= 7; day++)
                {
                    var date = localDate.AddDays(day);
                    if (!schedule.DaysOfWeek.Contains(date.DayOfWeek))
                    {
                        continue;
                    }

                    var candidate = ToInstant(date.ToDateTime(timeOfDay), zone);
                    if (candidate > after)
                    {
                        return candidate;
                    }
                }

                return null;
            default:
                return null;
        }
    }

    private static DateTimeOffset ToInstant(DateTime local, TimeZoneInfo zone)
    {
        // 夏令时跳过的时刻顺延到跳变之后；重复的时刻取第一次出现。
        while (zone.IsInvalidTime(local))
        {
            local = local.AddMinutes(30);
        }

        var offset = zone.IsAmbiguousTime(local)
            ? zone.GetAmbiguousTimeOffsets(local).Max()
            : zone.GetUtcOffset(local);
        // 数据库只接受 UTC 时间。
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }
}
