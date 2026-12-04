namespace Aglaea.PluginSdk.Data;

/// <summary>
/// 插件的键值存储，适合保存设置等少量数据。值以 JSON 保存。需要查询或大量数据时，请使用 <see cref="PluginDbContext"/>。
/// </summary>
/// <typeparam name="TPlugin">插件入口类型，用于确定数据所属的插件。</typeparam>
/// <remarks>以作用域生存期注入。插件卸载后数据仍然保留。</remarks>
public interface IPluginStore<TPlugin> where TPlugin : AglaeaPlugin
{
    /// <summary>
    /// 获取值。键不存在时返回 <c>default</c>。
    /// </summary>
    Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// 设置值。
    /// </summary>
    /// <remarks>键不能为空，最长 <see cref="PluginDatabase.MaxStoreKeyLength"/> 个字符。</remarks>
    Task SetAsync<T>(string key, T value, CancellationToken cancellationToken = default);

    /// <summary>
    /// 删除值。
    /// </summary>
    /// <returns>键是否存在。</returns>
    Task<bool> DeleteAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// 按序数顺序列出键。
    /// </summary>
    /// <param name="prefix">只列出以此开头的键。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    Task<IReadOnlyList<string>> ListKeysAsync(string? prefix = null, CancellationToken cancellationToken = default);
}
