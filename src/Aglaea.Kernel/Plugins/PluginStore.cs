using System.Text.Json;
using Aglaea.Kernel.Data;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Data;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Kernel.Plugins;

/// <summary>
/// 保存在内核数据库中的插件键值存储。
/// </summary>
internal sealed class PluginStore<TPlugin> : IPluginStore<TPlugin> where TPlugin : AglaeaPlugin
{
    private readonly AglaeaDbContext _db;
    private readonly TimeProvider _time;

    public PluginStore(TPlugin plugin, AglaeaDbContext db, TimeProvider time)
        : this(plugin.Context.Manifest.Id, db, time)
    {
    }

    internal PluginStore(string pluginId, AglaeaDbContext db, TimeProvider time)
    {
        PluginId = pluginId;
        _db = db;
        _time = time;
    }

    public string PluginId { get; }

    public async Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        ValidateKey(key);
        var json = await _db.PluginData.AsNoTracking()
            .Where(d => d.PluginId == PluginId && d.Key == key)
            .Select(d => d.Value)
            .FirstOrDefaultAsync(cancellationToken);
        return json == null ? default : JsonSerializer.Deserialize<T>(json, JsonSerializerOptions.Web);
    }

    public async Task SetAsync<T>(string key, T value, CancellationToken cancellationToken = default)
    {
        ValidateKey(key);
        var json = JsonSerializer.Serialize(value, JsonSerializerOptions.Web);
        var now = _time.GetUtcNow();
        await _db.Database.ExecuteSqlAsync($"""
            INSERT INTO "PluginData" ("PluginId", "Key", "Value", "UpdatedAt")
            VALUES ({PluginId}, {key}, {json}::jsonb, {now})
            ON CONFLICT ("PluginId", "Key") DO UPDATE SET "Value" = EXCLUDED."Value", "UpdatedAt" = EXCLUDED."UpdatedAt"
            """, cancellationToken);
    }

    public async Task<bool> DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        ValidateKey(key);
        return await _db.PluginData.Where(d => d.PluginId == PluginId && d.Key == key)
            .ExecuteDeleteAsync(cancellationToken) > 0;
    }

    public async Task<IReadOnlyList<string>> ListKeysAsync(string? prefix = null,
        CancellationToken cancellationToken = default)
    {
        var keys = await _db.PluginData.AsNoTracking()
            .Where(d => d.PluginId == PluginId)
            .Select(d => d.Key)
            .ToListAsync(cancellationToken);
        // 每个插件的键数量有限，在内存中按序数筛选与排序，避免 LIKE 转义与排序规则的差异。
        return keys
            .Where(k => string.IsNullOrEmpty(prefix) || k.StartsWith(prefix, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    private static void ValidateKey(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        if (key.Length > PluginDatabase.MaxStoreKeyLength)
        {
            throw new ArgumentException($"键最长 {PluginDatabase.MaxStoreKeyLength} 个字符。", nameof(key));
        }
    }
}
