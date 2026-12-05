using System.Text.Json.Nodes;
using Aglaea.Plugins.ClassIsland.Core.Configs;
using Aglaea.Plugins.ClassIsland.Core.Data;

namespace Aglaea.Plugins.ClassIsland.Core.Api;

/// <summary>
/// 配置对象摘要。
/// </summary>
public record ConfigObjectSummaryDto(Guid Id, ConfigKind Kind, Guid Key, string Name, DateTimeOffset UpdatedAt,
    JsonNode? Content = null);

/// <summary>
/// 配置对象。
/// </summary>
/// <param name="Content">ClassIsland 模型的 JSON。</param>
public record ConfigObjectDto(
    Guid Id,
    ConfigKind Kind,
    Guid Key,
    string Name,
    JsonObject Content,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<ConfigAssignmentDto> Assignments);

/// <summary>
/// 创建配置对象。
/// </summary>
/// <param name="Key">档案项的键（ClassIsland 中的 ID），省略时与对象 ID 相同。</param>
public record CreateConfigObjectRequest(ConfigKind Kind, string Name, JsonObject Content, Guid? Key = null);

/// <summary>
/// 修改配置对象。
/// </summary>
public record UpdateConfigObjectRequest(string Name, JsonObject Content);

/// <summary>
/// 配置分配。
/// </summary>
public record ConfigAssignmentDto(Guid Id, Guid ObjectId, ConfigTargetType TargetType, Guid TargetId,
    DateTimeOffset CreatedAt);

/// <summary>
/// 分配配置对象。
/// </summary>
public record AssignConfigRequest(ConfigTargetType TargetType, Guid TargetId);

/// <summary>
/// 直接分配给目标的配置对象。
/// </summary>
public record TargetAssignmentDto(ConfigAssignmentDto Assignment, ConfigObjectSummaryDto Object);

/// <summary>
/// 客户端某个数据源的有效内容。
/// </summary>
public record EffectiveSourceDto(string Source, int Version, JsonNode Content);

/// <summary>
/// 集控设置。
/// </summary>
public record ClassIslandSettingsDto(string OrganizationName);

internal static class CoreDtoMapping
{
    public static ConfigObjectSummaryDto ToSummary(this ConfigObject o, bool includeContent = false) =>
        new(o.Id, o.Kind, o.Key, o.Name, o.UpdatedAt, includeContent ? JsonNode.Parse(o.Content) : null);

    public static ConfigAssignmentDto ToDto(this ConfigAssignment a) =>
        new(a.Id, a.ObjectId, a.TargetType, a.TargetId, a.CreatedAt);

    public static ConfigObjectDto ToDto(this ConfigObject o, IEnumerable<ConfigAssignment> assignments) =>
        new(o.Id, o.Kind, o.Key, o.Name, JsonNode.Parse(o.Content)!.AsObject(), o.CreatedAt, o.UpdatedAt,
            assignments.Select(a => a.ToDto()).ToList());
}
