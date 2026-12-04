using System.Collections.Concurrent;
using System.Threading.Channels;
using Aglaea.Plugins.ClassIsland.Core.Commands;
using Aglaea.PluginSdk.Clients;
using ClassIsland.Shared.Protobuf.Enum;
using ClassIsland.Shared.Protobuf.Server;
using Google.Protobuf;

namespace Aglaea.Plugins.ClassIsland.V2.Grpc;

/// <summary>
/// v2 客户端的会话与命令流连接。每个客户端同时只有一个命令流，指令经单写者队列写入，避免并发写同一个流。
/// </summary>
public sealed class V2Connections : IClassIslandCommandChannel, IClientEventListener
{
    private readonly ConcurrentDictionary<Guid, ClientSessionHandle> _sessions = new();
    private readonly ConcurrentDictionary<Guid, V2Connection> _connections = new();

    /// <inheritdoc />
    public string BindingId => V2Binding.BindingId;

    /// <summary>
    /// 握手完成后登记会话。
    /// </summary>
    public void AddSession(ClientSessionHandle session) => _sessions[session.SessionId] = session;

    /// <summary>
    /// 查找会话。
    /// </summary>
    public ClientSessionHandle? GetSession(Guid sessionId) => _sessions.GetValueOrDefault(sessionId);

    /// <summary>
    /// 为会话打开命令流连接，替换该客户端已有的连接。
    /// </summary>
    public V2Connection Attach(ClientSessionHandle session)
    {
        var connection = new V2Connection(session);
        _connections.AddOrUpdate(session.Cuid, connection, (_, old) =>
        {
            old.Close();
            return connection;
        });
        // 客户端只在启动时拉取清单。命令流（重新）连接后通知一次，使客户端获得离线期间的变更，
        // 客户端只会下载版本更新的数据源。
        connection.Send(new ClientCommandDeliverScRsp { RetCode = Retcode.Success, Type = CommandTypes.DataUpdated });
        return connection;
    }

    /// <summary>
    /// 命令流结束后移除连接与会话。
    /// </summary>
    public void Detach(V2Connection connection)
    {
        _connections.TryRemove(new KeyValuePair<Guid, V2Connection>(connection.Session.Cuid, connection));
        _sessions.TryRemove(connection.Session.SessionId, out _);
        connection.Close();
    }

    /// <inheritdoc />
    public ValueTask<bool> SendAsync(Guid cuid, CommandTypes type, IMessage? payload,
        CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(_connections.TryGetValue(cuid, out var connection) && connection.Send(
            new ClientCommandDeliverScRsp
            {
                RetCode = Retcode.Success,
                Type = type,
                Payload = payload?.ToByteString() ?? ByteString.Empty,
            }));

    /// <inheritdoc />
    public ValueTask OnClientEventAsync(ClientEvent clientEvent, CancellationToken cancellationToken)
    {
        // 内核关闭了会话（心跳超时、被拒绝或删除、被新会话替换）：断开对应的命令流。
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
}

/// <summary>
/// 一个命令流连接。
/// </summary>
public sealed class V2Connection(ClientSessionHandle session)
{
    private readonly Channel<ClientCommandDeliverScRsp> _outgoing = Channel.CreateBounded<ClientCommandDeliverScRsp>(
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
    public ChannelReader<ClientCommandDeliverScRsp> Outgoing => _outgoing.Reader;

    /// <summary>
    /// 放入发送队列。队列已满或连接已关闭时返回 false。
    /// </summary>
    public bool Send(ClientCommandDeliverScRsp message) => !_closed.IsCancellationRequested && _outgoing.Writer.TryWrite(message);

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
