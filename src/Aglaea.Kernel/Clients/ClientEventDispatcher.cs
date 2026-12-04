using System.Threading.Channels;
using Aglaea.PluginSdk.Clients;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aglaea.Kernel.Clients;

/// <summary>
/// 发布客户端事件。
/// </summary>
public interface IClientEventPublisher
{
    /// <summary>
    /// 发布事件。事件在后台依次分发给监听器，此方法立即返回。应在相应的数据库变更提交后调用。
    /// </summary>
    void Publish(ClientEvent clientEvent);
}

/// <summary>
/// 按发生顺序将客户端事件分发给全部 <see cref="IClientEventListener"/>。
/// </summary>
public sealed partial class ClientEventDispatcher(IServiceProvider services, ILogger<ClientEventDispatcher> logger)
    : BackgroundService, IClientEventPublisher
{
    private readonly Channel<ClientEvent> _channel =
        Channel.CreateUnbounded<ClientEvent>(new UnboundedChannelOptions { SingleReader = true });

    /// <inheritdoc />
    public void Publish(ClientEvent clientEvent) => _channel.Writer.TryWrite(clientEvent);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var listeners = services.GetServices<IClientEventListener>().ToArray();
        await foreach (var clientEvent in _channel.Reader.ReadAllAsync(stoppingToken))
        {
            foreach (var listener in listeners)
            {
                try
                {
                    await listener.OnClientEventAsync(clientEvent, stoppingToken);
                }
                catch (Exception e) when (!stoppingToken.IsCancellationRequested)
                {
                    LogListenerFailed(e, listener.GetType().FullName, clientEvent.Kind, clientEvent.ClientId);
                }
            }
        }
    }

    [LoggerMessage(LogLevel.Error, "客户端事件监听器 {Listener} 处理 {Kind} 事件（客户端 {ClientId}）时出错。")]
    private partial void LogListenerFailed(Exception exception, string? listener, ClientEventKind kind, Guid clientId);
}
