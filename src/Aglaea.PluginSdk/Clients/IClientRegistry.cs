namespace Aglaea.PluginSdk.Clients;

/// <summary>
/// 客户端审批状态。
/// </summary>
public enum ClientApprovalState
{
    /// <summary>
    /// 等待管理员审批。
    /// </summary>
    Pending,

    /// <summary>
    /// 已批准，可以建立会话。
    /// </summary>
    Approved,

    /// <summary>
    /// 已拒绝。
    /// </summary>
    Rejected,
}

/// <summary>
/// 客户端注册请求。
/// </summary>
/// <param name="BindingId">绑定 ID，如 <c>classisland-v2</c>。</param>
/// <param name="Cuid">客户端唯一 ID。</param>
/// <param name="EnrollmentCode">注册码。为空时按服务器配置决定是否允许注册。</param>
/// <param name="RemoteIp">客户端连接 IP。</param>
/// <param name="Info">客户端信息。</param>
/// <param name="Capabilities">客户端能力。</param>
public record ClientRegistrationRequest(
    string BindingId,
    Guid Cuid,
    string? EnrollmentCode = null,
    string? RemoteIp = null,
    ClientInfo? Info = null,
    IReadOnlyCollection<string>? Capabilities = null);

/// <summary>
/// 客户端注册结果。
/// </summary>
/// <param name="ClientId">客户端在 Aglaea 中的 ID。</param>
/// <param name="ApprovalState">审批状态。只有已批准的客户端可以建立会话。</param>
/// <param name="IsNew">是否为新注册的客户端。</param>
public record ClientRegistrationResult(Guid ClientId, ClientApprovalState ApprovalState, bool IsNew);

/// <summary>
/// 客户端会话。
/// </summary>
/// <param name="SessionId">会话 ID。</param>
/// <param name="ClientId">客户端 ID。</param>
/// <param name="Cuid">客户端唯一 ID。</param>
public record ClientSessionHandle(Guid SessionId, Guid ClientId, Guid Cuid);

/// <summary>
/// 客户端登记表。由客户端绑定调用，向内核报告客户端的注册、会话与信息。
/// </summary>
/// <remarks>
/// 会话打开即在线，会话关闭或心跳超时即离线。每个客户端同时只有一个会话，打开新会话会关闭旧会话。
/// 内核关闭会话时（心跳超时、客户端被拒绝或删除、被新会话替换）会发出 <see cref="ClientEventKind.Offline"/> 事件，
/// 绑定应监听该事件并断开对应的连接。
/// </remarks>
public interface IClientRegistry
{
    /// <summary>
    /// 注册客户端。已注册的客户端再次注册时更新其信息，不改变所属节点与审批状态。
    /// </summary>
    /// <exception cref="DomainException">注册码无效，或服务器要求注册码而未提供。</exception>
    Task<ClientRegistrationResult> RegisterAsync(ClientRegistrationRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 注销客户端（客户端主动退出集控）。
    /// </summary>
    Task UnregisterAsync(Guid cuid, CancellationToken cancellationToken = default);

    /// <summary>
    /// 为已批准的客户端打开会话。
    /// </summary>
    /// <exception cref="DomainException">客户端未注册、未批准或已被拒绝。</exception>
    Task<ClientSessionHandle> OpenSessionAsync(string bindingId, Guid cuid, string? remoteIp,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 报告会话心跳。只更新内存中的状态，可以频繁调用。
    /// </summary>
    /// <returns>会话是否仍然有效。返回 <c>false</c> 时绑定应断开连接。</returns>
    bool Heartbeat(Guid sessionId);

    /// <summary>
    /// 关闭会话。
    /// </summary>
    Task CloseSessionAsync(Guid sessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 更新客户端信息。
    /// </summary>
    Task UpdateInfoAsync(Guid cuid, ClientInfo info, CancellationToken cancellationToken = default);

    /// <summary>
    /// 更新客户端能力（全量替换）。
    /// </summary>
    Task UpdateCapabilitiesAsync(Guid cuid, IReadOnlyCollection<string> capabilities,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 查询客户端是否在线。
    /// </summary>
    bool IsOnline(Guid cuid);
}
