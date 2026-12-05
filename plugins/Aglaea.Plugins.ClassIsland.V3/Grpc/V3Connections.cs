using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Threading.Channels;
using Aglaea.Plugins.ClassIsland.Core.ClientPlugins;
using Aglaea.Plugins.ClassIsland.Core.Commands;
using Aglaea.Plugins.ClassIsland.V3.Protocol;
using Aglaea.Plugins.ClassIsland.V3.Security;
using Aglaea.PluginSdk.Clients;
using ClassIsland.Shared.Protobuf.Enum;
using Google.Protobuf;

namespace Aglaea.Plugins.ClassIsland.V3.Grpc;

/// <summary>
/// v3 客户端的会话、待完成的会话随机数与消息流连接。每个客户端同时只有一条消息流，消息经单写者队列写入。
/// </summary>
public sealed class V3Connections(V3ServerKey serverKey, TimeProvider time)
    : IClassIslandCommandChannel, IClientPluginDelivery, IClientEventListener
{
    private static readonly TimeSpan NonceLifetime = TimeSpan.FromSeconds(60);

    private readonly ConcurrentDictionary<Guid, ClientSessionHandle> _sessions = new();
    private readonly ConcurrentDictionary<Guid, V3Connection> _connections = new();
    private readonly ConcurrentDictionary<Guid, PendingNonce> _nonces = new();

    /// <inheritdoc cref="IClassIslandCommandChannel.BindingId" />
    public string BindingId => V3Binding.BindingId;

    /// <summary>
    /// 为客户端生成新的随机数，替换该客户端之前未使用的随机数。
    /// </summary>
    public byte[] CreateNonce(Guid cuid)
    {
        var now = time.GetUtcNow();
        foreach (var (key, pending) in _nonces)
        {
            if (now - pending.CreatedAt > NonceLifetime)
            {
                _nonces.TryRemove(key, out _);
            }
        }

        var nonce = RandomNumberGenerator.GetBytes(V3Crypto.NonceLength);
        _nonces[cuid] = new PendingNonce(nonce, now);
        return nonce;
    }

    /// <summary>
    /// 取出并校验随机数。随机数只能使用一次。
    /// </summary>
    public bool TryConsumeNonce(Guid cuid, ReadOnlySpan<byte> nonce) =>
        _nonces.TryRemove(cuid, out var pending) &&
        time.GetUtcNow() - pending.CreatedAt <= NonceLifetime &&
        CryptographicOperations.FixedTimeEquals(pending.Nonce, nonce);

    /// <summary>
    /// 登记会话。
    /// </summary>
    public void AddSession(ClientSessionHandle session) => _sessions[session.SessionId] = session;

    /// <summary>
    /// 按 CUID 与会话 ID 查找会话。
    /// </summary>
    public ClientSessionHandle? GetSession(Guid cuid, Guid sessionId) =>
        _sessions.TryGetValue(sessionId, out var session) && session.Cuid == cuid ? session : null;

    /// <summary>
    /// 移除会话。
    /// </summary>
    public void RemoveSession(Guid sessionId) => _sessions.TryRemove(sessionId, out _);

    /// <summary>
    /// 为会话打开消息流连接，替换该客户端已有的连接。
    /// </summary>
    public V3Connection Attach(ClientSessionHandle session)
    {
        var connection = new V3Connection(session);
        _connections.AddOrUpdate(session.Cuid, connection, (_, old) =>
        {
            old.Close();
            return connection;
        });
        // 连接后通知一次，使客户端获得离线期间的变更。
        connection.Send(new ServerMessage { Command = new Command { Type = (int)CommandTypes.DataUpdated } });
        return connection;
    }

    /// <summary>
    /// 消息流结束后移除连接与会话。
    /// </summary>
    public void Detach(V3Connection connection)
    {
        _connections.TryRemove(new KeyValuePair<Guid, V3Connection>(connection.Session.Cuid, connection));
        _sessions.TryRemove(connection.Session.SessionId, out _);
        connection.Close();
    }

    /// <summary>
    /// 断开客户端的消息流。
    /// </summary>
    public void Disconnect(Guid cuid)
    {
        if (_connections.TryGetValue(cuid, out var connection))
        {
            connection.Close();
        }
    }

    /// <inheritdoc />
    public ValueTask<bool> SendAsync(Guid cuid, CommandTypes type, IMessage? payload,
        CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(Send(cuid, new ServerMessage
        {
            Command = new Command
            {
                Type = (int)type,
                Payload = payload?.ToByteString() ?? ByteString.Empty,
            },
        }));

    /// <inheritdoc />
    public async ValueTask<bool> SendAsync(Guid cuid, ClientPluginOperation operation,
        CancellationToken cancellationToken = default)
    {
        if (!_connections.ContainsKey(cuid))
        {
            return false;
        }

        if (operation.Package is not { } package)
        {
            return Send(cuid, new ServerMessage
            {
                UninstallPlugin = new UninstallPlugin { RequestId = operation.RequestId, PluginId = operation.PluginId },
            });
        }

        await serverKey.EnsureLoadedAsync(cancellationToken);
        return Send(cuid, new ServerMessage
        {
            InstallPlugin = new InstallPlugin
            {
                RequestId = operation.RequestId,
                PluginId = package.PluginId,
                Version = package.Version,
                Name = package.Name,
                DownloadPath = V3Binding.PluginDownloadPath(package.PluginId, package.Version),
                Size = package.Size,
                Sha256 = ByteString.CopyFrom(package.Sha256),
                Signature = ByteString.CopyFrom(serverKey.Sign(
                    V3Crypto.PluginPayload(package.PluginId, package.Version, package.Sha256))),
            },
        });
    }

    /// <summary>
    /// 向在线客户端发送消息。
    /// </summary>
    public bool Send(Guid cuid, ServerMessage message) =>
        _connections.TryGetValue(cuid, out var connection) && connection.Send(message);

    /// <inheritdoc />
    public ValueTask OnClientEventAsync(ClientEvent clientEvent, CancellationToken cancellationToken)
    {
        // 内核关闭了会话（心跳超时、被拒绝或删除、被新会话替换）：断开对应的消息流。
        if (clientEvent is { Kind: ClientEventKind.Offline, SessionId: { } sessionId })
        {
            _sessions.TryRemove(sessionId, out _);
            if (_connections.TryGetValue(clientEvent.Cuid, out var connection) &&
                connection.Session.SessionId == sessionId)
            {
                connection.Close();
            }
        }

        return ValueTask.CompletedTask;
    }

    private sealed record PendingNonce(byte[] Nonce, DateTimeOffset CreatedAt);
}

/// <summary>
/// 一条消息流连接。
/// </summary>
public sealed class V3Connection(ClientSessionHandle session)
{
    private readonly Channel<ServerMessage> _outgoing = Channel.CreateBounded<ServerMessage>(
        new BoundedChannelOptions(256) { SingleReader = true, FullMode = BoundedChannelFullMode.DropWrite });

    private readonly CancellationTokenSource _closed = new();

    /// <summary>
    /// 会话。
    /// </summary>
    public ClientSessionHandle Session { get; } = session;

    /// <summary>
    /// 连接关闭时取消。
    /// </summary>
    public CancellationToken Closed => _closed.Token;

    /// <summary>
    /// 待发送的消息。
    /// </summary>
    public ChannelReader<ServerMessage> Outgoing => _outgoing.Reader;

    /// <summary>
    /// 放入发送队列。队列已满或连接已关闭时返回 false。
    /// </summary>
    public bool Send(ServerMessage message) => !_closed.IsCancellationRequested && _outgoing.Writer.TryWrite(message);

    /// <summary>
    /// 关闭连接。
    /// </summary>
    public void Close()
    {
        _outgoing.Writer.TryComplete();
        try
        {
            _closed.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }
}
