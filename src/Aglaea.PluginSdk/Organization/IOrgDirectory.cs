namespace Aglaea.PluginSdk.Organization;

/// <summary>
/// 组织节点的只读快照。
/// </summary>
/// <param name="Id">节点 ID。</param>
/// <param name="ParentId">父节点 ID。根节点为 null。</param>
/// <param name="Name">名称。</param>
/// <param name="Kind">类型，例如 <c>school</c>、<c>grade</c>、<c>class</c>。</param>
/// <param name="AncestorIds">从根节点到父节点的祖先节点 ID。</param>
public sealed record OrgNodeSnapshot(Guid Id, Guid? ParentId, string Name, string Kind,
    IReadOnlyList<Guid> AncestorIds);

/// <summary>
/// 查询组织树的只读接口，供功能插件使用。
/// </summary>
/// <remarks>不做权限过滤：插件应先用 <see cref="IAccessControl"/> 检查当前用户的权限。</remarks>
public interface IOrgDirectory
{
    /// <summary>
    /// 根节点 ID。
    /// </summary>
    Guid RootId { get; }

    /// <summary>
    /// 获取节点。不存在时返回 null。
    /// </summary>
    Task<OrgNodeSnapshot?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取从根节点到指定节点（含）的路径。节点不存在时返回空列表。
    /// </summary>
    Task<IReadOnlyList<OrgNodeSnapshot>> GetPathAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取指定节点及其所有后代节点的 ID。节点不存在时返回空列表。
    /// </summary>
    Task<IReadOnlyList<Guid>> GetSubtreeIdsAsync(Guid id, CancellationToken cancellationToken = default);
}
