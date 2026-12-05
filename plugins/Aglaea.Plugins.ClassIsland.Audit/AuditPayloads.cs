using ClassIsland.Shared.Protobuf.AuditEvent;
using ClassIsland.Shared.Protobuf.Enum;
using Google.Protobuf;
using Google.Protobuf.Reflection;

namespace Aglaea.Plugins.ClassIsland.Audit;

/// <summary>
/// 把审计事件的 protobuf 内容转换为 JSON。
/// </summary>
internal static class AuditPayloads
{
    /// <summary>
    /// 内容的最大长度（字节），超过时只记录长度。崩溃堆栈通常远小于此值。
    /// </summary>
    public const int MaxPayloadBytes = 256 * 1024;

    private static readonly JsonFormatter Formatter = new(JsonFormatter.Settings.Default.WithFormatDefaultValues(true));

    /// <summary>
    /// 事件类型对应的内容消息，没有内容的事件返回 null。
    /// </summary>
    public static MessageDescriptor? DescriptorOf(AuditEvents auditEvent) => auditEvent switch
    {
        AuditEvents.AuthorizeSuccess or AuditEvents.AuthorizeFailed => AuthorizeEvent.Descriptor,
        AuditEvents.AppSettingsUpdated => AppSettingsUpdated.Descriptor,
        AuditEvents.ClassChangeCompleted => ClassChangeCompleted.Descriptor,
        AuditEvents.ClassPlanUpdated or AuditEvents.TimeLayoutUpdated or AuditEvents.SubjectUpdated =>
            ProfileItemUpdated.Descriptor,
        AuditEvents.AppCrashed => AppCrashed.Descriptor,
        AuditEvents.PluginInstalled => PluginInstalled.Descriptor,
        AuditEvents.PluginUninstalled => PluginUninstalled.Descriptor,
        _ => null,
    };

    /// <summary>
    /// 转换事件内容。无法解析时记录原始内容的 Base64。
    /// </summary>
    public static string? ToJson(AuditEvents auditEvent, ByteString payload)
    {
        if (payload.IsEmpty)
        {
            return null;
        }

        if (payload.Length > MaxPayloadBytes)
        {
            return $$"""{"truncated":true,"length":{{payload.Length}}}""";
        }

        var descriptor = DescriptorOf(auditEvent);
        if (descriptor != null)
        {
            try
            {
                return Formatter.Format(descriptor.Parser.ParseFrom(payload));
            }
            catch (InvalidProtocolBufferException)
            {
                // 按原始内容记录。
            }
        }

        return System.Text.Json.JsonSerializer.Serialize(new { raw = payload.ToBase64() });
    }
}
