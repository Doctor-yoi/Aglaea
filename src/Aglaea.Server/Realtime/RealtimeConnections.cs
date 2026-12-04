using System.Collections.Concurrent;
using System.Security.Claims;
using Aglaea.Kernel.Access;
using Microsoft.AspNetCore.SignalR;

namespace Aglaea.Server.Realtime;

/// <summary>
/// 一个实时连接。
/// </summary>
internal sealed class RealtimeConnection(HubCallerContext context, Guid userId, ClaimsPrincipal principal,
    DateTimeOffset? expiresAt, UserAccess access)
{
    private UserAccess _access = access;

    public string ConnectionId => context.ConnectionId;

    public Guid UserId { get; } = userId;

    /// <summary>
    /// 建立连接时使用的身份，用于定期校验安全戳。
    /// </summary>
    public ClaimsPrincipal Principal { get; } = principal;

    /// <summary>
    /// 访问令牌的过期时间。令牌过期后连接被断开，Web 端需要用新的令牌重连。
    /// </summary>
    public DateTimeOffset? ExpiresAt { get; } = expiresAt;

    /// <summary>
    /// 用户的权限快照。定期刷新，使授权变化在不重连的情况下生效。
    /// </summary>
    public UserAccess Access
    {
        get => Volatile.Read(ref _access);
        set => Volatile.Write(ref _access, value);
    }

    public void Abort() => context.Abort();
}

/// <summary>
/// 当前全部实时连接。
/// </summary>
internal sealed class RealtimeConnections
{
    private readonly ConcurrentDictionary<string, RealtimeConnection> _connections = new();

    public int Count => _connections.Count;

    public void Add(RealtimeConnection connection) => _connections[connection.ConnectionId] = connection;

    public void Remove(string connectionId) => _connections.TryRemove(connectionId, out _);

    public IReadOnlyList<RealtimeConnection> GetAll() => _connections.Values.ToList();
}
