using Aglaea.PluginSdk.Plugins;

namespace Aglaea.Kernel.Plugins;

/// <summary>
/// 插件加载顺序的解析结果。
/// </summary>
/// <param name="LoadOrder">可以加载的插件 ID，依赖总在被依赖者之后。</param>
/// <param name="Failures">无法加载的插件 ID 及原因。</param>
public sealed record PluginLoadOrder(IReadOnlyList<string> LoadOrder, IReadOnlyDictionary<string, string> Failures);

/// <summary>
/// 根据插件依赖关系解析加载顺序。
/// </summary>
public static class PluginLoadOrderResolver
{
    /// <summary>
    /// 解析加载顺序。必选依赖缺失、必选依赖无法加载或存在循环依赖的插件会被排除并记录原因；
    /// 可选依赖缺失时忽略，存在时保证先于依赖它的插件加载。
    /// </summary>
    public static PluginLoadOrder Resolve(IEnumerable<PluginManifest> manifests)
    {
        var nodes = new Dictionary<string, PluginManifest>(StringComparer.Ordinal);
        var failures = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var manifest in manifests)
        {
            if (!nodes.TryAdd(manifest.Id, manifest))
            {
                failures[manifest.Id] = $"存在多个 ID 为 {manifest.Id} 的插件。";
            }
        }

        foreach (var id in failures.Keys)
        {
            nodes.Remove(id);
        }

        // 反复剔除必选依赖不可用的插件，直到稳定。
        bool changed;
        do
        {
            changed = false;
            foreach (var (id, manifest) in nodes.ToList())
            {
                var missing = manifest.Dependencies.FirstOrDefault(d => d.IsRequired && !nodes.ContainsKey(d.Id));
                if (missing == null)
                {
                    continue;
                }

                failures[id] = failures.ContainsKey(missing.Id)
                    ? $"依赖的必选插件 {missing.Id} 无法加载。"
                    : $"缺少依赖的必选插件 {missing.Id}。";
                nodes.Remove(id);
                changed = true;
            }
        } while (changed);

        // Kahn 拓扑排序，同一层按 ID 排序以保证结果稳定。
        var edges = nodes.Values.ToDictionary(
            m => m.Id,
            m => m.Dependencies.Select(d => d.Id).Where(nodes.ContainsKey).Distinct().ToList());
        var inDegree = edges.ToDictionary(x => x.Key, x => x.Value.Count);
        var dependents = nodes.Keys.ToDictionary(x => x, _ => new List<string>());
        foreach (var (id, dependencies) in edges)
        {
            foreach (var dependency in dependencies)
            {
                dependents[dependency].Add(id);
            }
        }

        var ready = new SortedSet<string>(inDegree.Where(x => x.Value == 0).Select(x => x.Key), StringComparer.Ordinal);
        var order = new List<string>();
        while (ready.Count > 0)
        {
            var id = ready.Min!;
            ready.Remove(id);
            order.Add(id);
            foreach (var dependent in dependents[id])
            {
                if (--inDegree[dependent] == 0)
                {
                    ready.Add(dependent);
                }
            }
        }

        foreach (var id in inDegree.Where(x => x.Value > 0).Select(x => x.Key))
        {
            failures[id] = "插件之间存在循环依赖。";
        }

        return new PluginLoadOrder(order, failures);
    }
}
