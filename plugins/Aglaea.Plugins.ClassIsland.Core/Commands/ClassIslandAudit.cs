using ClassIsland.Shared.Protobuf.Enum;
using Google.Protobuf;

namespace Aglaea.Plugins.ClassIsland.Core.Commands;

/// <summary>
/// 客户端上报的审计事件。
/// </summary>
/// <param name="ClientId">客户端 ID。</param>
/// <param name="Cuid">客户端唯一 ID。</param>
/// <param name="OrgNodeId">客户端所属节点 ID。</param>
/// <param name="Event">事件类型。</param>
/// <param name="Payload">事件内容（对应事件类型的 protobuf 消息）。</param>
/// <param name="Timestamp">客户端记录的事件时间。</param>
/// <param name="ReceivedAt">服务器收到事件的时间。</param>
public sealed record ClassIslandAuditEvent(
    Guid ClientId,
    Guid Cuid,
    Guid OrgNodeId,
    AuditEvents Event,
    ByteString Payload,
    DateTimeOffset Timestamp,
    DateTimeOffset ReceivedAt);

/// <summary>
/// 接收客户端审计事件，由审计插件等实现。没有实现时事件被丢弃。
/// </summary>
public interface IClassIslandAuditSink
{
    /// <summary>
    /// 写入审计事件。
    /// </summary>
    ValueTask WriteAsync(ClassIslandAuditEvent auditEvent, CancellationToken cancellationToken = default);
}
