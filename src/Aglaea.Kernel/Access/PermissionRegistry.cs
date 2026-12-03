using Microsoft.Extensions.Logging;

namespace Aglaea.Kernel.Access;

/// <summary>
/// 所有已知的权限点，由内核与已加载插件注册的 <see cref="PermissionSource"/> 汇总而成。
/// </summary>
public sealed class PermissionRegistry
{
    private readonly Dictionary<string, PermissionInfo> _permissions = new(StringComparer.Ordinal);

    public PermissionRegistry(IEnumerable<PermissionSource> sources, ILogger<PermissionRegistry> logger)
    {
        foreach (var source in sources)
        {
            foreach (var permission in source.Permissions)
            {
                if (permission.Id == KernelPermissions.All || !_permissions.TryAdd(permission.Id, permission))
                {
                    logger.LogWarning("来自 {Source} 的权限点 {Permission} 与已有权限点重复或使用了保留 ID，已忽略。",
                        source.SourceId, permission.Id);
                }
            }
        }
    }

    /// <summary>
    /// 全部权限点，按 ID 排序。
    /// </summary>
    public IReadOnlyList<PermissionInfo> All => _permissions.Values.OrderBy(p => p.Id, StringComparer.Ordinal).ToList();

    /// <summary>
    /// 判断权限点是否存在。
    /// </summary>
    public bool Contains(string permission) => _permissions.ContainsKey(permission);

    /// <summary>
    /// 查找权限点。
    /// </summary>
    public PermissionInfo? Find(string permission) => _permissions.GetValueOrDefault(permission);
}
