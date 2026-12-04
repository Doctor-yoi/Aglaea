using System.Text.Json.Nodes;
using Aglaea.Plugins.ClassIsland.Core.Data;

namespace Aglaea.Plugins.ClassIsland.Core.Configs;

/// <summary>
/// 客户端的有效配置：沿组织树从根节点、各级节点到客户端本身合并分配的配置对象得到。
/// </summary>
public sealed class EffectiveConfig
{
    /// <summary>
    /// 档案项，按类型和键（小写的 GUID 字符串）排序。
    /// </summary>
    public Dictionary<ConfigKind, SortedDictionary<string, JsonNode>> ProfileItems { get; } = new()
    {
        [ConfigKind.Subject] = new(StringComparer.Ordinal),
        [ConfigKind.TimeLayout] = new(StringComparer.Ordinal),
        [ConfigKind.ClassPlan] = new(StringComparer.Ordinal),
        [ConfigKind.ClassPlanGroup] = new(StringComparer.Ordinal),
    };

    /// <summary>
    /// 按字段合并后的策略字段。没有任何策略时为 null。
    /// </summary>
    public JsonObject? Policy { get; set; }

    /// <summary>
    /// 凭据。
    /// </summary>
    public JsonNode? Credential { get; set; }

    /// <summary>
    /// 默认设置。
    /// </summary>
    public JsonNode? DefaultSettings { get; set; }

    /// <summary>
    /// 组件配置。
    /// </summary>
    public JsonNode? Components { get; set; }
}

/// <summary>
/// 合并各层级的配置对象。
/// </summary>
public static class EffectiveConfigMerger
{
    /// <summary>
    /// 按从远到近的顺序（根节点、各级节点、客户端）合并各层级分配的配置对象。
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>档案项取并集，相同键时近的覆盖远的。</item>
    /// <item>策略按字段合并，近的覆盖远的；值为 null 的字段表示继承。</item>
    /// <item>凭据、默认设置、组件配置取最近的一个。</item>
    /// <item>同一层级有多个同类对象时，按修改时间先后应用，后修改的优先。</item>
    /// </list>
    /// </remarks>
    public static EffectiveConfig Merge(IEnumerable<IEnumerable<ConfigObject>> levels)
    {
        var result = new EffectiveConfig();
        foreach (var level in levels)
        {
            foreach (var obj in level.OrderBy(o => o.UpdatedAt).ThenBy(o => o.Id))
            {
                var content = JsonNode.Parse(obj.Content);
                if (content == null)
                {
                    continue;
                }

                switch (obj.Kind)
                {
                    case var kind when kind.IsProfileItem():
                        result.ProfileItems[kind][obj.Key.ToString("D")] = content;
                        break;
                    case ConfigKind.Policy when content is JsonObject fields:
                        result.Policy ??= new JsonObject();
                        foreach (var (name, value) in fields)
                        {
                            if (value != null)
                            {
                                result.Policy[name] = value.DeepClone();
                            }
                        }

                        break;
                    case ConfigKind.Credential:
                        result.Credential = content;
                        break;
                    case ConfigKind.DefaultSettings:
                        result.DefaultSettings = content;
                        break;
                    case ConfigKind.Components:
                        result.Components = content;
                        break;
                }
            }
        }

        return result;
    }
}
