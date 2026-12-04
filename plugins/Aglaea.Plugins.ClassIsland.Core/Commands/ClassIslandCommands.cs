using Aglaea.PluginSdk.Clients;
using ClassIsland.Shared.Protobuf.Enum;
using Google.Protobuf;

namespace Aglaea.Plugins.ClassIsland.Core.Commands;

/// <summary>
/// 向某种绑定的在线客户端发送 ClassIsland 指令，由客户端绑定插件实现。
/// </summary>
public interface IClassIslandCommandChannel
{
    /// <summary>
    /// 绑定 ID，与客户端会话的绑定 ID 对应。
    /// </summary>
    string BindingId { get; }

    /// <summary>
    /// 向在线客户端发送指令。
    /// </summary>
    /// <returns>是否已放入客户端的发送队列。客户端不在线时返回 false。</returns>
    ValueTask<bool> SendAsync(Guid cuid, CommandTypes type, IMessage? payload,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// 按客户端当前会话的绑定选择指令通道发送 ClassIsland 指令。
/// </summary>
public sealed class ClassIslandCommandSender(
    IEnumerable<IClassIslandCommandChannel> channels,
    IClientDirectory clients)
{
    /// <summary>
    /// 向在线客户端发送指令。
    /// </summary>
    /// <returns>是否已放入客户端的发送队列。客户端不在线或其绑定不支持时返回 false。</returns>
    public async ValueTask<bool> SendAsync(Guid cuid, CommandTypes type, IMessage? payload = null,
        CancellationToken cancellationToken = default)
    {
        var client = await clients.GetByCuidAsync(cuid, cancellationToken);
        var channel = client is not { IsOnline: true }
            ? null
            : channels.FirstOrDefault(c => c.BindingId == client.BindingId);
        return channel != null && await channel.SendAsync(cuid, type, payload, cancellationToken);
    }
}
