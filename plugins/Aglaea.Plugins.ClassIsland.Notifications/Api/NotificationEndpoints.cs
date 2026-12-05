using Aglaea.Plugins.ClassIsland.Notifications.Data;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Auditing;
using Aglaea.PluginSdk.Clients;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Plugins.ClassIsland.Notifications.Api;

/// <summary>
/// 集控通知的管理端点。
/// </summary>
/// <remarks>
/// 发送、管理定时通知和查看记录都需要在每个目标节点（或目标客户端所属节点）上拥有
/// <see cref="NotificationPermissions.Send"/>；看不到全部目标的定时通知与记录不会列出。
/// </remarks>
internal static class NotificationEndpoints
{
    public static void MapNotificationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/v1/classisland/notifications").WithTags("ClassIsland");
        api.MapPost("/send", SendAsync).WithName("SendClassIslandNotification").WithSummary("立即发送通知")
            .WithDescription("向节点下（含子节点）的已批准客户端与指定的客户端发送通知。不在线或不支持的客户端会被跳过并在结果中列出。");

        api.MapGet("/schedules", ListSchedulesAsync).WithName("ListClassIslandNotificationSchedules")
            .WithSummary("获取定时通知列表");
        api.MapPost("/schedules", CreateScheduleAsync).WithName("CreateClassIslandNotificationSchedule")
            .WithSummary("创建定时通知");
        api.MapGet("/schedules/{id:guid}", GetScheduleAsync).WithName("GetClassIslandNotificationSchedule")
            .WithSummary("获取定时通知");
        api.MapPut("/schedules/{id:guid}", UpdateScheduleAsync).WithName("UpdateClassIslandNotificationSchedule")
            .WithSummary("修改定时通知");
        api.MapDelete("/schedules/{id:guid}", DeleteScheduleAsync).WithName("DeleteClassIslandNotificationSchedule")
            .WithSummary("删除定时通知");

        api.MapGet("/records", ListRecordsAsync).WithName("ListClassIslandNotificationRecords")
            .WithSummary("获取发送记录")
            .WithDescription("按发送时间倒序返回最近的发送记录。");
    }

    private static async Task<Ok<NotificationRecordDto>> SendAsync(SendNotificationRequest request,
        NotificationDispatcher dispatcher, NotificationAccess targetAccess, IAccessControl access,
        IOperationLogScope operationLog, CancellationToken cancellationToken)
    {
        var content = ValidateContent(request.Notification);
        var (orgNodeIds, clientIds) = NormalizeTargets(request.OrgNodeIds, request.ClientIds);
        await targetAccess.EnsureCanSendAsync(orgNodeIds, clientIds, cancellationToken);

        var record = await dispatcher.DispatchAsync(content, orgNodeIds, clientIds, access.UserId, null,
            cancellationToken);
        operationLog.TargetType = "classisland.notification";
        operationLog.TargetId = record.Id.ToString();
        operationLog.Summary = $"发送集控通知：{Summary(content)}";
        operationLog.OrgNodeId = orgNodeIds.Count == 1 && clientIds.Count == 0 ? orgNodeIds[0] : null;
        return TypedResults.Ok(record.ToDto());
    }

    private static async Task<Ok<List<NotificationScheduleDto>>> ListSchedulesAsync(NotificationsDbContext db,
        NotificationAccess targetAccess, CancellationToken cancellationToken)
    {
        await targetAccess.EnsureCanSendAnyAsync(cancellationToken);
        var schedules = await db.Schedules.AsNoTracking().OrderBy(s => s.Name).ToListAsync(cancellationToken);
        var result = new List<NotificationScheduleDto>();
        foreach (var schedule in schedules)
        {
            if (await targetAccess.CanSendAsync(schedule.OrgNodeIds, schedule.ClientIds, cancellationToken))
            {
                result.Add(schedule.ToDto());
            }
        }

        return TypedResults.Ok(result);
    }

    private static async Task<Ok<NotificationScheduleDto>> GetScheduleAsync(Guid id, NotificationsDbContext db,
        NotificationAccess targetAccess, CancellationToken cancellationToken)
    {
        var schedule = await FindScheduleAsync(db, id, cancellationToken);
        await targetAccess.EnsureCanSendAsync(schedule.OrgNodeIds, schedule.ClientIds, cancellationToken);
        return TypedResults.Ok(schedule.ToDto());
    }

    private static async Task<Created<NotificationScheduleDto>> CreateScheduleAsync(
        SaveNotificationScheduleRequest request, NotificationsDbContext db, NotificationAccess targetAccess,
        IAccessControl access, IOperationLogScope operationLog, TimeProvider time,
        CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var schedule = new NotificationSchedule { Id = Guid.NewGuid(), CreatedBy = access.UserId, CreatedAt = now };
        Apply(schedule, request, now);
        await targetAccess.EnsureCanSendAsync(schedule.OrgNodeIds, schedule.ClientIds, cancellationToken);

        db.Schedules.Add(schedule);
        await db.SaveChangesAsync(cancellationToken);
        Log(operationLog, schedule, $"创建定时通知 {schedule.Name}");
        return TypedResults.Created($"/api/v1/classisland/notifications/schedules/{schedule.Id}", schedule.ToDto());
    }

    private static async Task<Ok<NotificationScheduleDto>> UpdateScheduleAsync(Guid id,
        SaveNotificationScheduleRequest request, NotificationsDbContext db, NotificationAccess targetAccess,
        IOperationLogScope operationLog, TimeProvider time, CancellationToken cancellationToken)
    {
        var schedule = await FindScheduleAsync(db, id, cancellationToken, tracking: true);
        await targetAccess.EnsureCanSendAsync(schedule.OrgNodeIds, schedule.ClientIds, cancellationToken);
        Apply(schedule, request, time.GetUtcNow());
        await targetAccess.EnsureCanSendAsync(schedule.OrgNodeIds, schedule.ClientIds, cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        Log(operationLog, schedule, $"修改定时通知 {schedule.Name}");
        return TypedResults.Ok(schedule.ToDto());
    }

    private static async Task<NoContent> DeleteScheduleAsync(Guid id, NotificationsDbContext db,
        NotificationAccess targetAccess, IOperationLogScope operationLog, CancellationToken cancellationToken)
    {
        var schedule = await FindScheduleAsync(db, id, cancellationToken, tracking: true);
        await targetAccess.EnsureCanSendAsync(schedule.OrgNodeIds, schedule.ClientIds, cancellationToken);
        db.Schedules.Remove(schedule);
        await db.SaveChangesAsync(cancellationToken);
        Log(operationLog, schedule, $"删除定时通知 {schedule.Name}");
        return TypedResults.NoContent();
    }

    private static async Task<Ok<List<NotificationRecordDto>>> ListRecordsAsync(NotificationsDbContext db,
        NotificationAccess targetAccess, Guid? scheduleId, int? limit, CancellationToken cancellationToken)
    {
        await targetAccess.EnsureCanSendAnyAsync(cancellationToken);
        var take = Math.Clamp(limit ?? 50, 1, 200);
        var query = db.Records.AsNoTracking();
        if (scheduleId is { } sid)
        {
            query = query.Where(r => r.ScheduleId == sid);
        }

        // 过滤掉看不到全部目标的记录后仍尽量返回 take 条。
        var result = new List<NotificationRecordDto>();
        var skip = 0;
        while (result.Count < take)
        {
            var batch = await query.OrderByDescending(r => r.SentAt).Skip(skip).Take(take)
                .ToListAsync(cancellationToken);
            foreach (var record in batch)
            {
                if (result.Count < take &&
                    await targetAccess.CanSendAsync(record.OrgNodeIds, record.ClientIds, cancellationToken))
                {
                    result.Add(record.ToDto());
                }
            }

            if (batch.Count < take)
            {
                break;
            }

            skip += batch.Count;
        }

        return TypedResults.Ok(result);
    }

    private static void Apply(NotificationSchedule schedule, SaveNotificationScheduleRequest request,
        DateTimeOffset now)
    {
        var name = request.Name.Trim();
        if (name.Length is 0 or > NotificationSchedule.MaxNameLength)
        {
            throw Invalid($"名称不能为空，且不超过 {NotificationSchedule.MaxNameLength} 个字符。");
        }

        schedule.Name = name;
        schedule.Content = ValidateContent(request.Notification);
        (schedule.OrgNodeIds, schedule.ClientIds) = NormalizeTargets(request.OrgNodeIds, request.ClientIds);
        schedule.Recurrence = request.Recurrence;
        schedule.IsEnabled = request.IsEnabled;
        schedule.UpdatedAt = now;

        switch (request.Recurrence)
        {
            case NotificationRecurrence.Once:
                schedule.RunAt = request.RunAt?.ToUniversalTime() ?? throw Invalid("请指定发送时间。");
                schedule.TimeOfDay = null;
                schedule.DaysOfWeek = [];
                schedule.TimeZone = "UTC";
                break;
            case NotificationRecurrence.Weekly:
                schedule.RunAt = null;
                schedule.TimeOfDay = request.TimeOfDay ?? throw Invalid("请指定发送时刻。");
                schedule.DaysOfWeek = request.DaysOfWeek?.Distinct().Order().ToList() ?? [];
                if (schedule.DaysOfWeek.Count == 0 || schedule.DaysOfWeek.Any(d => !Enum.IsDefined(d)))
                {
                    throw Invalid("请选择每周发送的日期。");
                }

                var zone = request.TimeZone?.Trim();
                if (string.IsNullOrEmpty(zone) || !TimeZoneInfo.TryFindSystemTimeZoneById(zone, out _))
                {
                    throw Invalid($"时区“{request.TimeZone}”不存在。");
                }

                schedule.TimeZone = zone;
                break;
            default:
                throw Invalid("重复方式无效。");
        }

        schedule.NextRunAt = NotificationScheduleCalculator.Next(schedule, now);
    }

    private static NotificationContent ValidateContent(NotificationContentDto? dto)
    {
        if (dto is null)
        {
            throw Invalid("请填写通知内容。");
        }

        var content = dto.ToModel();
        if (content.Content.Length is 0 or > NotificationMappings.MaxContentLength)
        {
            throw Invalid($"通知正文不能为空，且不超过 {NotificationMappings.MaxContentLength} 个字符。");
        }

        if (content.Mask.Length > NotificationMappings.MaxMaskLength)
        {
            throw Invalid($"通知标题不超过 {NotificationMappings.MaxMaskLength} 个字符。");
        }

        if (!double.IsFinite(content.DurationSeconds) || content.DurationSeconds is < 1 or > 600)
        {
            throw Invalid("显示时长应在 1 到 600 秒之间。");
        }

        if (content.RepeatCount is < 1 or > 20)
        {
            throw Invalid("重复次数应在 1 到 20 之间。");
        }

        return content;
    }

    private static (List<Guid> OrgNodeIds, List<Guid> ClientIds) NormalizeTargets(List<Guid>? orgNodeIds,
        List<Guid>? clientIds)
    {
        var nodes = orgNodeIds?.Distinct().ToList() ?? [];
        var clients = clientIds?.Distinct().ToList() ?? [];
        if (nodes.Count + clients.Count == 0)
        {
            throw Invalid("请选择发送对象。");
        }

        if (nodes.Count + clients.Count > NotificationMappings.MaxTargets)
        {
            throw Invalid($"发送对象不超过 {NotificationMappings.MaxTargets} 个。");
        }

        return (nodes, clients);
    }

    private static async Task<NotificationSchedule> FindScheduleAsync(NotificationsDbContext db, Guid id,
        CancellationToken cancellationToken, bool tracking = false)
    {
        var query = tracking ? db.Schedules : db.Schedules.AsNoTracking();
        return await query.FirstOrDefaultAsync(s => s.Id == id, cancellationToken)
               ?? throw new DomainException(DomainErrorKind.NotFound, "classisland_notification_schedule_not_found",
                   "定时通知不存在。");
    }

    private static string Summary(NotificationContent content)
    {
        var text = string.IsNullOrEmpty(content.Mask) ? content.Content : $"{content.Mask} {content.Content}";
        return text.Length > 40 ? text[..40] + "…" : text;
    }

    private static void Log(IOperationLogScope operationLog, NotificationSchedule schedule, string summary)
    {
        operationLog.TargetType = "classisland.notification-schedule";
        operationLog.TargetId = schedule.Id.ToString();
        operationLog.Summary = summary;
    }

    private static DomainException Invalid(string message) =>
        new(DomainErrorKind.Invalid, "classisland_notification_invalid", message);
}
