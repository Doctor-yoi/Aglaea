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

/// <summary>
/// 内存中的客户端目录。
/// </summary>
internal sealed class FakeClientDirectory(FakeOrgDirectory org) : Aglaea.PluginSdk.Clients.IClientDirectory
{
    public List<Aglaea.PluginSdk.Clients.ClientSnapshot> Clients { get; } = [];

    public Aglaea.PluginSdk.Clients.ClientSnapshot Add(Guid orgNodeId, bool online, string bindingId = "test")
    {
        var client = new Aglaea.PluginSdk.Clients.ClientSnapshot(Guid.NewGuid(), Guid.NewGuid(), bindingId, orgNodeId,
            null, null, Aglaea.PluginSdk.Clients.ClientApprovalState.Approved, online, online ? Guid.NewGuid() : null,
            [], null, null);
        Clients.Add(client);
        return client;
    }

    public Task<Aglaea.PluginSdk.Clients.ClientSnapshot?> GetAsync(Guid clientId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Clients.FirstOrDefault(c => c.ClientId == clientId));

    public Task<Aglaea.PluginSdk.Clients.ClientSnapshot?> GetByCuidAsync(Guid cuid,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Clients.FirstOrDefault(c => c.Cuid == cuid));

    public async Task<IReadOnlyList<Aglaea.PluginSdk.Clients.ClientSnapshot>> ListAsync(
        Aglaea.PluginSdk.Clients.ClientSelector selector, CancellationToken cancellationToken = default)
    {
        var nodes = new HashSet<Guid>();
        foreach (var id in selector.OrgNodeIds)
        {
            nodes.UnionWith(await org.GetSubtreeIdsAsync(id, cancellationToken));
        }

        return Clients.Where(c => nodes.Contains(c.OrgNodeId))
            .Where(c => selector.Online == null || c.IsOnline == selector.Online).ToList();
    }

    public Task<Aglaea.PluginSdk.Clients.ClientTargets> ResolveTargetsAsync(IReadOnlyCollection<Guid> orgNodeIds,
        IReadOnlyCollection<string> requiredCapabilities, bool onlineOnly = true,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}

/// <summary>
/// 记录发送的指令。
/// </summary>
internal sealed class RecordingCommandChannel : Aglaea.Plugins.ClassIsland.Core.Commands.IClassIslandCommandChannel
{
    public string BindingId => "test";

    public ConcurrentQueue<(Guid Cuid, global::ClassIsland.Shared.Protobuf.Enum.CommandTypes Type)> Sent { get; } = new();

    public ValueTask<bool> SendAsync(Guid cuid, global::ClassIsland.Shared.Protobuf.Enum.CommandTypes type,
        Google.Protobuf.IMessage? payload, CancellationToken cancellationToken = default)
    {
        Sent.Enqueue((cuid, type));
        return ValueTask.FromResult(true);
    }

    public List<Guid> Drain()
    {
        var result = new List<Guid>();
        while (Sent.TryDequeue(out var item))
        {
            result.Add(item.Cuid);
        }

        return result;
    }
}
