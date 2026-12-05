using Aglaea.Plugins.ClassIsland.Notifications;
using Aglaea.Plugins.ClassIsland.Notifications.Data;

namespace Aglaea.Plugins.ClassIsland.Tests;

public sealed class NotificationScheduleCalculatorTests
{
    private static NotificationSchedule Weekly(string time, string zone, params DayOfWeek[] days) => new()
    {
        Recurrence = NotificationRecurrence.Weekly,
        TimeOfDay = TimeOnly.Parse(time),
        DaysOfWeek = [..days],
        TimeZone = zone,
    };

    [Fact]
    public void Once_ReturnsRunAtOnlyWhenInFuture()
    {
        var runAt = new DateTimeOffset(2026, 12, 7, 8, 0, 0, TimeSpan.Zero);
        var schedule = new NotificationSchedule { Recurrence = NotificationRecurrence.Once, RunAt = runAt };

        Assert.Equal(runAt, NotificationScheduleCalculator.Next(schedule, runAt.AddMinutes(-1)));
        Assert.Null(NotificationScheduleCalculator.Next(schedule, runAt));
    }

    [Fact]
    public void Weekly_UsesScheduleTimeZone()
    {
        // 2026-12-07 是周一。上海 07:50 = UTC 前一天 23:50。
        var schedule = Weekly("07:50", "Asia/Shanghai", DayOfWeek.Monday);
        var after = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

        var next = NotificationScheduleCalculator.Next(schedule, after);

        Assert.Equal(new DateTimeOffset(2026, 12, 6, 23, 50, 0, TimeSpan.Zero), next);
        Assert.Equal(TimeSpan.Zero, next!.Value.Offset); // 数据库只接受 UTC。
    }

    [Fact]
    public void Weekly_SkipsPassedTimeToNextMatchingDay()
    {
        var schedule = Weekly("08:00", "UTC", DayOfWeek.Monday, DayOfWeek.Wednesday);
        var mondayAfterRun = new DateTimeOffset(2026, 12, 7, 8, 0, 0, TimeSpan.Zero);

        Assert.Equal(new DateTimeOffset(2026, 12, 9, 8, 0, 0, TimeSpan.Zero),
            NotificationScheduleCalculator.Next(schedule, mondayAfterRun));
    }

    [Fact]
    public void Weekly_SingleDayWrapsToNextWeek()
    {
        var schedule = Weekly("08:00", "UTC", DayOfWeek.Monday);
        var mondayAfterRun = new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

        Assert.Equal(new DateTimeOffset(2026, 12, 14, 8, 0, 0, TimeSpan.Zero),
            NotificationScheduleCalculator.Next(schedule, mondayAfterRun));
    }

    [Fact]
    public void Weekly_MovesTimeInDstGapForward()
    {
        // 纽约 2027-03-14（周日）02:00 跳到 03:00。
        var schedule = Weekly("02:30", "America/New_York", DayOfWeek.Sunday);
        var after = new DateTimeOffset(2027, 3, 13, 12, 0, 0, TimeSpan.Zero);

        var next = NotificationScheduleCalculator.Next(schedule, after);

        Assert.Equal(new DateTimeOffset(2027, 3, 14, 3, 0, 0, TimeSpan.FromHours(-4)), next);
    }

    [Fact]
    public void Weekly_WithoutDays_ReturnsNull()
    {
        Assert.Null(NotificationScheduleCalculator.Next(Weekly("08:00", "UTC"), DateTimeOffset.UnixEpoch));
    }
}
