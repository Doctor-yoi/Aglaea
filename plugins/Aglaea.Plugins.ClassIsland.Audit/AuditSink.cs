using Aglaea.Plugins.ClassIsland.Audit.Data;
using Aglaea.Plugins.ClassIsland.Core.Commands;

namespace Aglaea.Plugins.ClassIsland.Audit;

/// <summary>
/// 把客户端审计事件写入数据库。
/// </summary>
internal sealed class AuditSink(AuditDbContext db) : IClassIslandAuditSink
{
    /// <inheritdoc />
    public async ValueTask WriteAsync(ClassIslandAuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        db.Records.Add(new ClientAuditRecord
        {
            ClientId = auditEvent.ClientId,
            Cuid = auditEvent.Cuid,
            OrgNodeId = auditEvent.OrgNodeId,
            Event = auditEvent.Event.ToString(),
            Details = AuditPayloads.ToJson(auditEvent.Event, auditEvent.Payload),
            Timestamp = auditEvent.Timestamp.ToUniversalTime(),
            ReceivedAt = auditEvent.ReceivedAt.ToUniversalTime(),
        });
        await db.SaveChangesAsync(cancellationToken);
    }
}
