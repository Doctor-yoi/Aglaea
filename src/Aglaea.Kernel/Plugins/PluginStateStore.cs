using System.Text.Json;

namespace Aglaea.Kernel.Plugins;

/// <summary>
/// 插件的持久化状态：停用列表与待卸载列表。
/// </summary>
/// <remarks>
/// 插件在服务容器构建之前加载，此时数据库尚不可用，因此状态保存在插件数据目录下的 JSON 文件中。
/// </remarks>
internal sealed class PluginStateStore(string path)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly Lock _lock = new();

    public sealed class State
    {
        public SortedSet<string> Disabled { get; set; } = new(StringComparer.Ordinal);
        public SortedSet<string> PendingUninstall { get; set; } = new(StringComparer.Ordinal);
    }

    public State Read()
    {
        lock (_lock)
        {
            if (!File.Exists(path))
            {
                return new State();
            }

            var state = JsonSerializer.Deserialize<State>(File.ReadAllText(path), JsonOptions) ?? new State();
            state.Disabled = new SortedSet<string>(state.Disabled, StringComparer.Ordinal);
            state.PendingUninstall = new SortedSet<string>(state.PendingUninstall, StringComparer.Ordinal);
            return state;
        }
    }

    public void Update(Action<State> update)
    {
        lock (_lock)
        {
            var state = Read();
            update(state);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(state, JsonOptions));
            File.Move(temp, path, overwrite: true);
        }
    }
}
