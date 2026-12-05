namespace Aglaea.Plugins.ClassIsland.Notifications.Data;

/// <summary>
/// 通知内容，对应 ClassIsland 的 <c>SendNotification</c> 指令。
/// </summary>
public sealed class NotificationContent
{
    /// <summary>
    /// 遮罩文字（通知开头显示的标题），为空时客户端显示“集控通知”。
    /// </summary>
    public string Mask { get; set; } = "";

    /// <summary>
    /// 通知正文，滚动显示。
    /// </summary>
    public string Content { get; set; } = "";

    /// <summary>
    /// 正文单次显示时长（秒）。
    /// </summary>
    public double DurationSeconds { get; set; } = 10;

    /// <summary>
    /// 正文重复显示次数。
    /// </summary>
    public int RepeatCount { get; set; } = 1;

    /// <summary>
    /// 是否为紧急通知（插队显示）。
    /// </summary>
    public bool IsEmergency { get; set; }

    /// <summary>
    /// 是否朗读。
    /// </summary>
    public bool IsSpeechEnabled { get; set; }

    /// <summary>
    /// 是否显示提醒特效。
    /// </summary>
    public bool IsEffectEnabled { get; set; } = true;

    /// <summary>
    /// 是否播放提示音。
    /// </summary>
    public bool IsSoundEnabled { get; set; } = true;

    /// <summary>
    /// 是否置顶显示。
    /// </summary>
    public bool IsTopmost { get; set; } = true;
}

/// <summary>
/// 定时通知的重复方式。
/// </summary>
public enum NotificationRecurrence
{
    /// <summary>
    /// 在 <see cref="NotificationSchedule.RunAt"/> 发送一次。
    /// </summary>
    Once,

    /// <summary>
    /// 每周在 <see cref="NotificationSchedule.DaysOfWeek"/> 的 <see cref="NotificationSchedule.TimeOfDay"/> 发送。
    /// </summary>
    Weekly,
}

/// <summary>
/// 定时通知。
/// </summary>
public sealed class NotificationSchedule
{
    /// <summary>
    /// 名称最大长度。
    /// </summary>
    public const int MaxNameLength = 128;

    /// <summary>
    /// ID。
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// 名称。
    /// </summary>
    public string Name { get; set; } = "";

    /// <summary>
    /// 通知内容。
    /// </summary>
    public NotificationContent Content { get; set; } = new();

    /// <summary>
    /// 目标节点（包括其下所有客户端）。
    /// </summary>
    public List<Guid> OrgNodeIds { get; set; } = [];

    /// <summary>
    /// 目标客户端。
    /// </summary>
    public List<Guid> ClientIds { get; set; } = [];

    /// <summary>
    /// 重复方式。
    /// </summary>
    public NotificationRecurrence Recurrence { get; set; }

    /// <summary>
    /// 只发送一次时的发送时间。
    /// </summary>
    public DateTimeOffset? RunAt { get; set; }

    /// <summary>
    /// 每周重复时一天中的发送时刻（<see cref="TimeZone"/> 时区）。
    /// </summary>
    public TimeOnly? TimeOfDay { get; set; }

    /// <summary>
    /// 每周重复时在哪些天发送。
    /// </summary>
    public List<DayOfWeek> DaysOfWeek { get; set; } = [];

    /// <summary>
    /// 每周重复使用的时区（IANA 名称，如 <c>Asia/Shanghai</c>）。
    /// </summary>
    public string TimeZone { get; set; } = "UTC";

    /// <summary>
    /// 是否启用。
    /// </summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>
    /// 下次发送时间。不再发送时为 null。
    /// </summary>
    public DateTimeOffset? NextRunAt { get; set; }

    /// <summary>
    /// 上次发送时间。
    /// </summary>
    public DateTimeOffset? LastRunAt { get; set; }

    /// <summary>
    /// 创建者。
    /// </summary>
    public Guid? CreatedBy { get; set; }

    /// <summary>
    /// 创建时间。
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// 修改时间。
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// 单个客户端的发送结果。
/// </summary>
public enum NotificationDeliveryStatus
{
    /// <summary>
    /// 已放入客户端的发送队列。
    /// </summary>
    Sent,

    /// <summary>
    /// 客户端不在线。
    /// </summary>
    Offline,

    /// <summary>
    /// 客户端不支持接收通知。
    /// </summary>
    Unsupported,
}

/// <summary>
/// 单个客户端的发送结果。
/// </summary>
public sealed class NotificationDelivery
{
    /// <summary>
    /// 客户端 ID。
    /// </summary>
    public Guid ClientId { get; set; }

    /// <summary>
    /// 发送时客户端的显示名称。
    /// </summary>
    public string Name { get; set; } = "";

    /// <summary>
    /// 结果。
    /// </summary>
    public NotificationDeliveryStatus Status { get; set; }
}

/// <summary>
/// 发送记录。
/// </summary>
public sealed class NotificationRecord
{
    /// <summary>
    /// ID。
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// 来源定时通知，即时发送时为 null。
    /// </summary>
    public Guid? ScheduleId { get; set; }

    /// <summary>
    /// 来源定时通知的名称。
    /// </summary>
    public string? ScheduleName { get; set; }

    /// <summary>
    /// 发送者，定时发送时为 null。
    /// </summary>
    public Guid? SentBy { get; set; }

    /// <summary>
    /// 发送时间。
    /// </summary>
    public DateTimeOffset SentAt { get; set; }

    /// <summary>
    /// 通知内容。
    /// </summary>
    public NotificationContent Content { get; set; } = new();

    /// <summary>
    /// 目标节点。
    /// </summary>
    public List<Guid> OrgNodeIds { get; set; } = [];

    /// <summary>
    /// 目标客户端。
    /// </summary>
    public List<Guid> ClientIds { get; set; } = [];

    /// <summary>
    /// 各客户端的发送结果。
    /// </summary>
    public List<NotificationDelivery> Deliveries { get; set; } = [];
}
