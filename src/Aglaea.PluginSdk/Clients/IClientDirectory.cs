namespace Aglaea.PluginSdk.Clients;

/// <summary>
/// 客户端的只读快照。
/// </summary>
/// <param name="ClientId">客户端 ID。</param>
/// <param name="Cuid">客户端唯一 ID。</param>
/// <param name="BindingId">最近一次使用的绑定。</param>
/// <param name="OrgNodeId">所属节点 ID。</param>
/// <param name="DisplayName">管理员设置的显示名称。</param>
/// <param name="ComputerName">计算机名称。</param>
/// <param name="ApprovalState">审批状态。</param>
/// <param name="IsOnline">是否在线。</param>
/// <param name="SessionId">当前会话 ID。离线时为 null。</param>
/// <param name="Capabilities">客户端最近一次上报的能力。</param>
/// <param name="Info">客户端最近一次上报的信息。</param>
/// <param name="LastSeenAt">最近一次通信时间。</param>
public sealed record ClientSnapshot(
    Guid ClientId,
    Guid Cuid,
    string BindingId,
    Guid OrgNodeId,
    string? DisplayName,
    string? ComputerName,
    ClientApprovalState ApprovalState,
    bool IsOnline,
    Guid? SessionId,
    IReadOnlyList<string> Capabilities,
    ClientInfo? Info,
    DateTimeOffset? LastSeenAt);

/// <summary>
/// 客户端筛选条件。
/// </summary>
/// <param name="OrgNodeIds">节点。</param>
/// <param name="IncludeDescendants">是否包含后代节点中的客户端。</param>
/// <param name="ApprovedOnly">是否只返回已批准的客户端。</param>
/// <param name="Online">在线状态，为 null 时不限。</param>
/// <param name="RequiredCapabilities">必须全部具备的能力，匹配规则见 <see cref="ClientCapabilities.Satisfies"/>。</param>
public sealed record ClientSelector(
    IReadOnlyCollection<Guid> OrgNodeIds,
    bool IncludeDescendants = true,
    bool ApprovedOnly = true,
    bool? Online = null,
    IReadOnlyCollection<string>? RequiredCapabilities = null);

/// <summary>
/// 客户端被批量操作跳过的原因。
/// </summary>
public enum ClientSkipReason
{
    /// <summary>
    /// 缺少所需能力。
    /// </summary>
    MissingCapabilities,

    /// <summary>
    /// 离线。
    /// </summary>
    Offline,
}

/// <summary>
/// 被跳过的客户端。
/// </summary>
/// <param name="Client">客户端。</param>
/// <param name="Reason">原因。</param>
/// <param name="MissingCapabilities">缺少的能力。</param>
public sealed record SkippedClient(ClientSnapshot Client, ClientSkipReason Reason,
    IReadOnlyList<string> MissingCapabilities);

/// <summary>
/// 批量操作的目标解析结果。
/// </summary>
/// <param name="Targets">可以执行操作的客户端。</param>
/// <param name="Skipped">被跳过的客户端及原因。</param>
public sealed record ClientTargets(IReadOnlyList<ClientSnapshot> Targets, IReadOnlyList<SkippedClient> Skipped);

/// <summary>
/// 查询客户端的只读接口，供功能插件使用。
/// </summary>
/// <remarks>
/// 不做权限过滤：插件应先用 <see cref="IAccessControl"/> 检查当前用户在相应节点上的权限。
/// 功能插件应只依赖能力，不关心客户端使用哪种绑定或哪个版本。
/// </remarks>
public interface IClientDirectory
{
    /// <summary>
    /// 按客户端 ID 获取客户端。
    /// </summary>
    Task<ClientSnapshot?> GetAsync(Guid clientId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 按 CUID 获取客户端。
    /// </summary>
    Task<ClientSnapshot?> GetByCuidAsync(Guid cuid, CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取符合条件的客户端。不存在的节点被忽略。
    /// </summary>
    Task<IReadOnlyList<ClientSnapshot>> ListAsync(ClientSelector selector,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 解析批量操作的目标：节点（含后代节点）中已批准的客户端，按是否具备全部所需能力、是否在线分为目标与被跳过的客户端。
    /// </summary>
    /// <param name="orgNodeIds">节点。</param>
    /// <param name="requiredCapabilities">所需能力。</param>
    /// <param name="onlineOnly">是否只选择在线的客户端。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    Task<ClientTargets> ResolveTargetsAsync(IReadOnlyCollection<Guid> orgNodeIds,
        IReadOnlyCollection<string> requiredCapabilities, bool onlineOnly = true,
        CancellationToken cancellationToken = default);
}
