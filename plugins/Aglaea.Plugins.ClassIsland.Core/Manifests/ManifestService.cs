using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Aglaea.Plugins.ClassIsland.Core.Configs;
using Aglaea.Plugins.ClassIsland.Core.Data;
using Aglaea.PluginSdk.Data;
using ClassIsland.Shared.Enums;
using ClassIsland.Shared.Models.Management;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Plugins.ClassIsland.Core.Manifests;

/// <summary>
/// 某个数据源当前的内容与版本。
/// </summary>
/// <param name="Version">版本。</param>
/// <param name="Content">JSON 内容。</param>
public sealed record ManifestSourceState(int Version, string Content);

/// <summary>
/// 客户端清单数据源的计算结果。
/// </summary>
/// <param name="Sources">下发的数据源。</param>
/// <param name="Changed">是否有数据源的版本发生变化。</param>
public sealed record ManifestSnapshot(IReadOnlyDictionary<string, ManifestSourceState> Sources, bool Changed);

/// <summary>
/// 核心插件的设置。
/// </summary>
/// <param name="OrganizationName">组织名称，客户端加入集控时显示。</param>
public sealed record ClassIslandCoreSettings(string OrganizationName)
{
    /// <summary>
    /// 默认设置。
    /// </summary>
    public static ClassIslandCoreSettings Default { get; } = new("Aglaea 集控");
}

/// <summary>
/// 计算客户端清单：有效配置的内容哈希变化时版本号加一，编辑、删除、分配调整与移动节点都能被客户端感知。
/// </summary>
public sealed class ManifestService(
    ClassIslandCoreDbContext db,
    EffectiveConfigService resolver,
    IPluginStore<ClassIslandCorePlugin> store,
    TimeProvider time)
{
    /// <summary>
    /// 清单中的 ClassIsland 核心版本。主版本号与客户端不同时客户端拒绝加入。
    /// </summary>
    public static readonly Version CoreVersion = new(2, 0, 0, 0);

    private const string SettingsKey = "settings";

    /// <summary>
    /// 计算客户端各数据源的内容，并在内容变化时更新版本。
    /// </summary>
    public async Task<ManifestSnapshot> RefreshAsync(Guid clientId, Guid orgNodeId,
        CancellationToken cancellationToken = default)
    {
        var payloads = ManifestSources.BuildPayloads(await resolver.ResolveAsync(clientId, orgNodeId,
            cancellationToken));

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // 同一客户端的清单可能被并发计算（例如拉取清单与配置变更通知同时发生），按客户端串行化。
        var lockKey = BitConverter.ToInt64(clientId.ToByteArray(), 0);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({lockKey})", cancellationToken);

        var states = await db.ManifestStates.Where(s => s.ClientId == clientId)
            .ToDictionaryAsync(s => s.Source, StringComparer.Ordinal, cancellationToken);
        var now = time.GetUtcNow();
        var result = new Dictionary<string, ManifestSourceState>(StringComparer.Ordinal);
        var changed = false;
        foreach (var source in ManifestSources.All)
        {
            var payload = payloads[source];
            states.TryGetValue(source, out var state);
            if (payload == null)
            {
                if (state == null || !ManifestSources.ServesEmptyWhenRemoved(source))
                {
                    continue;
                }

                payload = ManifestSources.EmptyPayload(source);
            }

            var content = payload.ToJsonString(ClassIslandJson.Options);
            var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
            if (state == null)
            {
                state = new ManifestState { ClientId = clientId, Source = source, Hash = hash, Version = 1, UpdatedAt = now };
                db.ManifestStates.Add(state);
                changed = true;
            }
            else if (state.Hash != hash)
            {
                state.Hash = hash;
                state.Version++;
                state.UpdatedAt = now;
                changed = true;
            }

            result[source] = new ManifestSourceState(state.Version, content);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new ManifestSnapshot(result, changed);
    }

    /// <summary>
    /// 生成客户端的集控清单。
    /// </summary>
    /// <param name="clientId">客户端 ID。</param>
    /// <param name="orgNodeId">客户端所属节点 ID。</param>
    /// <param name="sourceUrl">生成数据源 URL 的方法，参数为数据源名称。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task<ManagementManifest> BuildManifestAsync(Guid clientId, Guid orgNodeId,
        Func<string, string> sourceUrl, CancellationToken cancellationToken = default)
    {
        var snapshot = await RefreshAsync(clientId, orgNodeId, cancellationToken);
        var settings = await GetSettingsAsync(cancellationToken);
        return new ManagementManifest
        {
            ClassPlanSource = Source(ManifestSources.ClassPlan),
            TimeLayoutSource = Source(ManifestSources.TimeLayout),
            SubjectsSource = Source(ManifestSources.Subjects),
            DefaultSettingsSource = Source(ManifestSources.DefaultSettings),
            PolicySource = Source(ManifestSources.Policy),
            CredentialSource = Source(ManifestSources.Credential),
            ComponentsSource = Source(ManifestSources.Components),
            ServerKind = ManagementServerKind.ManagementServer,
            OrganizationName = settings.OrganizationName,
            CoreVersion = CoreVersion,
        };

        ReVersionString Source(string source) => snapshot.Sources.TryGetValue(source, out var state)
            ? new ReVersionString { Value = sourceUrl(source), Version = state.Version }
            : new ReVersionString();
    }

    /// <summary>
    /// 获取数据源的当前内容。数据源不下发时返回 null。
    /// </summary>
    public async Task<string?> GetSourceContentAsync(Guid clientId, Guid orgNodeId, string source,
        CancellationToken cancellationToken = default)
    {
        var snapshot = await RefreshAsync(clientId, orgNodeId, cancellationToken);
        return snapshot.Sources.TryGetValue(source, out var state) ? state.Content : null;
    }

    /// <summary>
    /// 获取核心插件的设置。
    /// </summary>
    public async Task<ClassIslandCoreSettings> GetSettingsAsync(CancellationToken cancellationToken = default) =>
        await store.GetAsync<ClassIslandCoreSettings>(SettingsKey, cancellationToken) ?? ClassIslandCoreSettings.Default;

    /// <summary>
    /// 保存核心插件的设置。
    /// </summary>
    public Task SetSettingsAsync(ClassIslandCoreSettings settings, CancellationToken cancellationToken = default) =>
        store.SetAsync(SettingsKey, settings, cancellationToken);
}
