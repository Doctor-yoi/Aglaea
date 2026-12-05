using Aglaea.Plugins.ClassIsland.Notifications.Data;

namespace Aglaea.Plugins.ClassIsland.Notifications.Api;

/// <summary>
/// 通知内容。
/// </summary>
public record NotificationContentDto(
    string Mask,
    string Content,
    double DurationSeconds,
    int RepeatCount,
    bool IsEmergency,
    bool IsSpeechEnabled,
    bool IsEffectEnabled,
    bool IsSoundEnabled,
    bool IsTopmost);

/// <summary>
/// 立即发送通知。
/// </summary>
public record SendNotificationRequest(
    NotificationContentDto Notification,
    List<Guid>? OrgNodeIds,
    List<Guid>? ClientIds);

/// <summary>
/// 创建或修改定时通知。
/// </summary>
public record SaveNotificationScheduleRequest(
    string Name,
    NotificationContentDto Notification,
    List<Guid>? OrgNodeIds,
    List<Guid>? ClientIds,
    NotificationRecurrence Recurrence,
    DateTimeOffset? RunAt,
    TimeOnly? TimeOfDay,
    List<DayOfWeek>? DaysOfWeek,
    string? TimeZone,
    bool IsEnabled);

/// <summary>
/// 定时通知。
/// </summary>
public record NotificationScheduleDto(
    Guid Id,
    string Name,
    NotificationContentDto Notification,
    List<Guid> OrgNodeIds,
    List<Guid> ClientIds,
    NotificationRecurrence Recurrence,
    DateTimeOffset? RunAt,
    TimeOnly? TimeOfDay,
    List<DayOfWeek> DaysOfWeek,
    string TimeZone,
    bool IsEnabled,
    DateTimeOffset? NextRunAt,
    DateTimeOffset? LastRunAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>
/// 单个客户端的发送结果。
/// </summary>
public record NotificationDeliveryDto(Guid ClientId, string Name, NotificationDeliveryStatus Status);

/// <summary>
/// 发送记录。
/// </summary>
public record NotificationRecordDto(
    Guid Id,
    Guid? ScheduleId,
    string? ScheduleName,
    Guid? SentBy,
    DateTimeOffset SentAt,
    NotificationContentDto Notification,
    List<Guid> OrgNodeIds,
    List<Guid> ClientIds,
    List<NotificationDeliveryDto> Deliveries);

internal static class NotificationMappings
{
    public const int MaxMaskLength = 64;
    public const int MaxContentLength = 2000;
    public const int MaxTargets = 500;

    public static NotificationContentDto ToDto(this NotificationContent c) => new(c.Mask, c.Content,
        c.DurationSeconds, c.RepeatCount, c.IsEmergency, c.IsSpeechEnabled, c.IsEffectEnabled, c.IsSoundEnabled,
        c.IsTopmost);

    public static NotificationContent ToModel(this NotificationContentDto d) => new()
    {
        Mask = d.Mask.Trim(),
        Content = d.Content.Trim(),
        DurationSeconds = d.DurationSeconds,
        RepeatCount = d.RepeatCount,
        IsEmergency = d.IsEmergency,
        IsSpeechEnabled = d.IsSpeechEnabled,
        IsEffectEnabled = d.IsEffectEnabled,
        IsSoundEnabled = d.IsSoundEnabled,
        IsTopmost = d.IsTopmost,
    };

    public static NotificationScheduleDto ToDto(this NotificationSchedule s) => new(s.Id, s.Name, s.Content.ToDto(),
        s.OrgNodeIds, s.ClientIds, s.Recurrence, s.RunAt, s.TimeOfDay, s.DaysOfWeek, s.TimeZone, s.IsEnabled,
        s.NextRunAt, s.LastRunAt, s.CreatedAt, s.UpdatedAt);

    public static NotificationRecordDto ToDto(this NotificationRecord r) => new(r.Id, r.ScheduleId, r.ScheduleName,
        r.SentBy, r.SentAt, r.Content.ToDto(), r.OrgNodeIds, r.ClientIds,
        r.Deliveries.Select(d => new NotificationDeliveryDto(d.ClientId, d.Name, d.Status)).ToList());
}
