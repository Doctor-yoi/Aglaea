using System.Text.Json;
using System.Text.Json.Nodes;
using Aglaea.Plugins.ClassIsland.Core.Configs;
using ClassIsland.Shared.Models.Management;

namespace Aglaea.Plugins.ClassIsland.Core.Manifests;

/// <summary>
/// 集控清单中的数据源。
/// </summary>
public static class ManifestSources
{
    /// <summary>
    /// 课表与课表群。
    /// </summary>
    public const string ClassPlan = "classplan";

    /// <summary>
    /// 时间表。
    /// </summary>
    public const string TimeLayout = "timelayout";

    /// <summary>
    /// 科目。
    /// </summary>
    public const string Subjects = "subjects";

    /// <summary>
    /// 默认设置。
    /// </summary>
    public const string DefaultSettings = "defaultsettings";

    /// <summary>
    /// 策略。
    /// </summary>
    public const string Policy = "policy";

    /// <summary>
    /// 凭据。
    /// </summary>
    public const string Credential = "credential";

    /// <summary>
    /// 组件配置。
    /// </summary>
    public const string Components = "components";

    /// <summary>
    /// 所有数据源。
    /// </summary>
    public static IReadOnlyList<string> All { get; } =
        [ClassPlan, TimeLayout, Subjects, DefaultSettings, Policy, Credential, Components];

    /// <summary>
    /// 是否为已知的数据源。
    /// </summary>
    public static bool IsKnown(string source) => All.Contains(source, StringComparer.Ordinal);

    /// <summary>
    /// 移除全部内容后是否仍然下发空内容。
    /// </summary>
    /// <remarks>
    /// 客户端只在版本更新时拉取数据源，停止下发会使客户端保留旧内容。档案、策略和凭据在移除后下发空内容或默认值，
    /// 使移除生效；默认设置和组件配置会整体替换客户端的当前配置，移除后停止下发，客户端保留最后一次的内容。
    /// </remarks>
    public static bool ServesEmptyWhenRemoved(string source) =>
        source is ClassPlan or TimeLayout or Subjects or Policy or Credential;

    /// <summary>
    /// 根据有效配置生成各数据源的内容。没有内容的数据源值为 null。
    /// </summary>
    public static Dictionary<string, JsonNode?> BuildPayloads(EffectiveConfig config)
    {
        var items = config.ProfileItems;
        return new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
        {
            [ClassPlan] = items[ConfigKind.ClassPlan].Count + items[ConfigKind.ClassPlanGroup].Count == 0
                ? null
                : new JsonObject
                {
                    ["ClassPlans"] = ToObject(items[ConfigKind.ClassPlan]),
                    ["ClassPlanGroups"] = ToObject(items[ConfigKind.ClassPlanGroup]),
                },
            [TimeLayout] = items[ConfigKind.TimeLayout].Count == 0
                ? null
                : new JsonObject { ["TimeLayouts"] = ToObject(items[ConfigKind.TimeLayout]) },
            [Subjects] = items[ConfigKind.Subject].Count == 0
                ? null
                : new JsonObject { ["Subjects"] = ToObject(items[ConfigKind.Subject]) },
            [DefaultSettings] = config.DefaultSettings?.DeepClone(),
            [Policy] = config.Policy == null ? null : BuildPolicy(config.Policy),
            [Credential] = config.Credential?.DeepClone(),
            [Components] = config.Components?.DeepClone(),
        };
    }

    /// <summary>
    /// 数据源被移除后下发的空内容。
    /// </summary>
    public static JsonNode EmptyPayload(string source) => source switch
    {
        ClassPlan => new JsonObject { ["ClassPlans"] = new JsonObject(), ["ClassPlanGroups"] = new JsonObject() },
        TimeLayout => new JsonObject { ["TimeLayouts"] = new JsonObject() },
        Subjects => new JsonObject { ["Subjects"] = new JsonObject() },
        Policy => BuildPolicy(new JsonObject()),
        Credential => ToNode(new ManagementCredentialConfig()),
        _ => throw new ArgumentOutOfRangeException(nameof(source), source, null),
    };

    private static JsonObject BuildPolicy(JsonObject fields)
    {
        var policy = ToNode(new ManagementPolicy());
        foreach (var (name, value) in fields)
        {
            if (policy.ContainsKey(name))
            {
                policy[name] = value?.DeepClone();
            }
        }

        return policy;
    }

    private static JsonObject ToNode<T>(T value)
    {
        var node = JsonSerializer.SerializeToNode(value, ClassIslandJson.Options)!.AsObject();
        // ObservableRecipient 的属性不属于配置。
        node.Remove("IsActive");
        return node;
    }

    private static JsonObject ToObject(SortedDictionary<string, JsonNode> items)
    {
        var obj = new JsonObject();
        foreach (var (key, value) in items)
        {
            obj[key] = value.DeepClone();
        }

        return obj;
    }
}
