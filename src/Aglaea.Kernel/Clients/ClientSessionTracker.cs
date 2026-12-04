using Microsoft.Extensions.Options;

namespace Aglaea.Kernel.Clients;

/// <summary>
/// 客户端会话。会话只保存在内存中，服务器重启后客户端需要重新连接。
/// </summary>
public sealed class ClientSession
{
    private readonly Lock _lock = new();
    private long _lastHeartbeatTicks;
    private Guid _orgNodeId;

    internal ClientSession(Guid sessionId, Guid clientId, Guid cuid, Guid orgNodeId, string bindingId,
        string? remoteIp, DateTimeOffset openedAt)
    {
        SessionId = sessionId;
        ClientId = clientId;
        Cuid = cuid;
        _orgNodeId = orgNodeId;
        BindingId = bindingId;
        RemoteIp = remoteIp;
        OpenedAt = openedAt;
        _lastHeartbeatTicks = openedAt.UtcTicks;
    }

    public Guid SessionId { get; }

    public Guid ClientId { get; }

    public Guid Cuid { get; }

    /// <summary>
    /// 客户端当前所属的节点 ID。客户端被移动时由内核更新。
    /// </summary>
    public Guid OrgNodeId
    {
        get
        {
            lock (_lock)
            {
                return _orgNodeId;
            }
        }
        internal set
        {
            lock (_lock)
            {
                _orgNodeId = value;
            }
        }
    }

    public string BindingId { get; }

    public string? RemoteIp { get; }

    public DateTimeOffset OpenedAt { get; }

    /// <summary>
    /// 最近一次心跳的时间。
    /// </summary>
    public DateTimeOffset LastHeartbeat => new(Interlocked.Read(ref _lastHeartbeatTicks), TimeSpan.Zero);

    internal void Touch(DateTimeOffset now) => Interlocked.Exchange(ref _lastHeartbeatTicks, now.UtcTicks);
}

/// <summary>
/// 在内存中跟踪客户端会话。每个客户端同时只有一个会话。
/// </summary>
public sealed class ClientSessionTracker(IOptions<ClientRegistryOptions> options, TimeProvider time)
{
    private readonly Lock _lock = new();
    private readonly Dictionary<Guid, ClientSession> _bySession = [];
    private readonly Dictionary<Guid, ClientSession> _byCuid = [];

    private TimeSpan Timeout => options.Value.HeartbeatTimeout;

    /// <summary>
    /// 在线客户端数量。
    /// </summary>
    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _byCuid.Count;
            }
        }
    }

    /// <summary>
    /// 打开会话。客户端已有的会话会被关闭并通过 <paramref name="replaced"/> 返回。
    /// </summary>
    public ClientSession Open(Guid clientId, Guid cuid, Guid orgNodeId, string bindingId, string? remoteIp,
        out ClientSession? replaced)
    {
        var session = new ClientSession(Guid.CreateVersion7(), clientId, cuid, orgNodeId, bindingId, remoteIp,
            time.GetUtcNow());
        lock (_lock)
        {
            if (_byCuid.Remove(cuid, out replaced))
            {
                _bySession.Remove(replaced.SessionId);
            }

            _byCuid[cuid] = session;
            _bySession[session.SessionId] = session;
        }

        return session;
    }

    /// <summary>
    /// 记录心跳。
    /// </summary>
    /// <returns>会话是否仍然有效。已关闭或已超时的会话返回 <c>false</c>。</returns>
    public bool Heartbeat(Guid sessionId)
    {
        var now = time.GetUtcNow();
        lock (_lock)
        {
            if (!_bySession.TryGetValue(sessionId, out var session) || now - session.LastHeartbeat > Timeout)
            {
                return false;
            }

            session.Touch(now);
            return true;
        }
    }

    /// <summary>
    /// 获取会话。
    /// </summary>
    public ClientSession? Get(Guid sessionId)
    {
        lock (_lock)
        {
            return _bySession.GetValueOrDefault(sessionId);
        }
    }

    /// <summary>
    /// 获取客户端的会话。
    /// </summary>
    public ClientSession? GetByCuid(Guid cuid)
    {
        lock (_lock)
        {
            return _byCuid.GetValueOrDefault(cuid);
        }
    }

    /// <summary>
    /// 判断客户端是否在线。
    /// </summary>
    public bool IsOnline(Guid cuid)
    {
        lock (_lock)
        {
            return _byCuid.ContainsKey(cuid);
        }
    }

    /// <summary>
    /// 获取全部在线客户端的 CUID。
    /// </summary>
    public List<Guid> GetOnlineCuids()
    {
        lock (_lock)
        {
            return [.. _byCuid.Keys];
        }
    }

    /// <summary>
    /// 获取全部会话的快照。
    /// </summary>
    public List<ClientSession> GetAll()
    {
        lock (_lock)
        {
            return [.. _bySession.Values];
        }
    }

    /// <summary>
    /// 关闭会话。
    /// </summary>
    /// <returns>被关闭的会话。会话不存在时返回 <c>null</c>。</returns>
    public ClientSession? Close(Guid sessionId)
    {
        lock (_lock)
        {
            if (!_bySession.Remove(sessionId, out var session))
            {
                return null;
            }

            _byCuid.Remove(session.Cuid);
            return session;
        }
    }

    /// <summary>
    /// 关闭客户端的会话。
    /// </summary>
    /// <returns>被关闭的会话。客户端不在线时返回 <c>null</c>。</returns>
    public ClientSession? CloseByCuid(Guid cuid)
    {
        lock (_lock)
        {
            if (!_byCuid.Remove(cuid, out var session))
            {
                return null;
            }

            _bySession.Remove(session.SessionId);
            return session;
        }
    }

    /// <summary>
    /// 关闭全部心跳超时的会话。
    /// </summary>
    /// <returns>被关闭的会话。</returns>
    public List<ClientSession> CloseExpired()
    {
        var deadline = time.GetUtcNow() - Timeout;
        lock (_lock)
        {
            var expired = _bySession.Values.Where(s => s.LastHeartbeat < deadline).ToList();
            foreach (var session in expired)
            {
                _bySession.Remove(session.SessionId);
                _byCuid.Remove(session.Cuid);
            }

            return expired;
        }
    }

    /// <summary>
    /// 更新在线客户端所属的节点。
    /// </summary>
    public void SetOrgNode(Guid cuid, Guid orgNodeId)
    {
        lock (_lock)
        {
            if (_byCuid.TryGetValue(cuid, out var session))
            {
                session.OrgNodeId = orgNodeId;
            }
        }
    }
}
