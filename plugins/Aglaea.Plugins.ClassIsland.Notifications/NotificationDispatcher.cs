using Aglaea.Plugins.ClassIsland.Core.Commands;
using Aglaea.Plugins.ClassIsland.Notifications.Data;
using Aglaea.PluginSdk.Clients;
using ClassIsland.Shared.Protobuf.Command;
using ClassIsland.Shared.Protobuf.Enum;

namespace Aglaea.Plugins.ClassIsland.Notifications;

/// <summary>
/// 向客户端发送通知并保存发送记录。
/// </summary>
internal sealed class NotificationDispatcher(
    IClientDirectory clients,
    ClassIslandCommandSender sender,
    NotificationsDbContext db,
    TimeProvider time)
{
    /// <summary>
    /// 向节点下（含子节点）的已批准客户端与指定的客户端发送通知，并保存发送记录。
    /// </summary>
    public async Task<NotificationRecord> DispatchAsync(NotificationContent content,
        IReadOnlyCollection<Guid> orgNodeIds, IReadOnlyCollection<Guid> clientIds, Guid? sentBy,
        NotificationSchedule? schedule, CancellationToken cancellationToken)
    {
        var targets = new Dictionary<Guid, ClientSnapshot>();
        if (orgNodeIds.Count > 0)
        {
            foreach (var client in await clients.ListAsync(new ClientSelector(orgNodeIds), cancellationToken))
            {
                targets.TryAdd(client.ClientId, client);
            }
        }

        foreach (var id in clientIds)
        {
            if (!targets.ContainsKey(id) && await clients.GetAsync(id, cancellationToken) is
                    { ApprovalState: ClientApprovalState.Approved } client)
            {
                targets.Add(id, client);
            }
        }

        var payload = ToCommand(content);
        var deliveries = new List<NotificationDelivery>(targets.Count);
        foreach (var client in targets.Values)
        {
            NotificationDeliveryStatus status;
            if (!client.IsOnline)
            {
                status = NotificationDeliveryStatus.Offline;
            }
            else if (!ClientCapabilities.Satisfies(client.Capabilities, ClientCapabilities.Notify))
            {
                status = NotificationDeliveryStatus.Unsupported;
            }
            else
            {
                status = await sender.SendAsync(client.Cuid, CommandTypes.SendNotification, payload, cancellationToken)
                    ? NotificationDeliveryStatus.Sent
                    : NotificationDeliveryStatus.Offline;
            }

            deliveries.Add(new NotificationDelivery
            {
                ClientId = client.ClientId,
                Name = client.DisplayName ?? client.ComputerName ?? client.Cuid.ToString(),
                Status = status,
            });
        }

        var record = new NotificationRecord
        {
            Id = Guid.NewGuid(),
            ScheduleId = schedule?.Id,
            ScheduleName = schedule?.Name,
            SentBy = sentBy,
            SentAt = time.GetUtcNow(),
            Content = Clone(content),
            OrgNodeIds = [..orgNodeIds],
            ClientIds = [..clientIds],
            Deliveries = deliveries,
        };
        db.Records.Add(record);
        await db.SaveChangesAsync(cancellationToken);
        return record;
    }

    /// <summary>
    /// 转换为 ClassIsland 的通知指令。
    /// </summary>
    public static SendNotification ToCommand(NotificationContent content) => new()
    {
        MessageMask = content.Mask,
        MessageContent = content.Content,
        DurationSeconds = content.DurationSeconds,
        RepeatCounts = content.RepeatCount,
        IsEmergency = content.IsEmergency,
        IsSpeechEnabled = content.IsSpeechEnabled,
        IsEffectEnabled = content.IsEffectEnabled,
        IsSoundEnabled = content.IsSoundEnabled,
        IsTopmost = content.IsTopmost,
    };

    private static NotificationContent Clone(NotificationContent c) => new()
    {
        Mask = c.Mask,
        Content = c.Content,
        DurationSeconds = c.DurationSeconds,
        RepeatCount = c.RepeatCount,
        IsEmergency = c.IsEmergency,
        IsSpeechEnabled = c.IsSpeechEnabled,
        IsEffectEnabled = c.IsEffectEnabled,
        IsSoundEnabled = c.IsSoundEnabled,
        IsTopmost = c.IsTopmost,
    };
}
