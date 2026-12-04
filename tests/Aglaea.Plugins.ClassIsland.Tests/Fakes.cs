using System.Collections.Concurrent;
using System.Text.Json;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Data;
using Aglaea.PluginSdk.Organization;

namespace Aglaea.Plugins.ClassIsland.Tests;

/// <summary>
/// 内存中的组织树。
/// </summary>
internal sealed class FakeOrgDirectory : IOrgDirectory
{
    private readonly Dictionary<Guid, (Guid? Parent, string Name)> _nodes = new();

    public FakeOrgDirectory() => _nodes[RootId] = (null, "学校");

    public Guid RootId { get; } = Guid.NewGuid();

    public Guid Add(Guid parent, string name)
    {
        var id = Guid.NewGuid();
        _nodes[id] = (parent, name);
        return id;
    }

    public void Move(Guid id, Guid parent) => _nodes[id] = (parent, _nodes[id].Name);

    public Task<OrgNodeSnapshot?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_nodes.ContainsKey(id) ? Snapshot(id) : null);

    public Task<IReadOnlyList<OrgNodeSnapshot>> GetPathAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (!_nodes.ContainsKey(id))
        {
            return Task.FromResult<IReadOnlyList<OrgNodeSnapshot>>([]);
        }

        var snapshot = Snapshot(id);
        return Task.FromResult<IReadOnlyList<OrgNodeSnapshot>>(
            snapshot.AncestorIds.Select(Snapshot).Append(snapshot).ToList());
    }

    public Task<IReadOnlyList<Guid>> GetSubtreeIdsAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Guid>>(_nodes.Keys.Where(n => n == id || Ancestors(n).Contains(id)).ToList());

    private OrgNodeSnapshot Snapshot(Guid id) =>
        new(id, _nodes[id].Parent, _nodes[id].Name, "group", Ancestors(id));

    private List<Guid> Ancestors(Guid id)
    {
        var result = new List<Guid>();
        for (var parent = _nodes[id].Parent; parent is { } p; parent = _nodes[p].Parent)
        {
            result.Insert(0, p);
        }

        return result;
    }
}

/// <summary>
/// 内存中的插件键值存储。
/// </summary>
internal sealed class FakePluginStore<TPlugin> : IPluginStore<TPlugin> where TPlugin : AglaeaPlugin
{
    private readonly ConcurrentDictionary<string, string> _values = new();

    public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default) =>
        Task.FromResult(_values.TryGetValue(key, out var json) ? JsonSerializer.Deserialize<T>(json) : default);

    public Task SetAsync<T>(string key, T value, CancellationToken cancellationToken = default)
    {
        _values[key] = JsonSerializer.Serialize(value);
        return Task.CompletedTask;
    }

    public Task<bool> DeleteAsync(string key, CancellationToken cancellationToken = default) =>
        Task.FromResult(_values.TryRemove(key, out _));

    public Task<IReadOnlyList<string>> ListKeysAsync(string? prefix = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<string>>(_values.Keys.Where(k => prefix == null || k.StartsWith(prefix))
            .Order(StringComparer.Ordinal).ToList());
}
