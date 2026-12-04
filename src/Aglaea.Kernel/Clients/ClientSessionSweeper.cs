using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Aglaea.Kernel.Clients;

/// <summary>
/// 定期关闭心跳超时的会话，并将在线客户端的最近通信时间写入数据库。
/// </summary>
public sealed partial class ClientSessionSweeper(
    IServiceScopeFactory scopeFactory,
    IOptions<ClientRegistryOptions> options,
    TimeProvider time,
    ILogger<ClientSessionSweeper> logger) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        using var timer = new PeriodicTimer(settings.SweepInterval, time);
        var lastFlush = time.GetUtcNow();
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var registry = scope.ServiceProvider.GetRequiredService<ClientRegistry>();
                await registry.CloseExpiredSessionsAsync(stoppingToken);
                if (time.GetUtcNow() - lastFlush >= settings.LastSeenFlushInterval)
                {
                    await registry.FlushLastSeenAsync(stoppingToken);
                    lastFlush = time.GetUtcNow();
                }
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                LogSweepFailed(e);
            }
        }
    }

    /// <inheritdoc />
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        try
        {
            // 服务器停止后会话全部失效，保存最后的心跳时间。
            await using var scope = scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ClientRegistry>().FlushLastSeenAsync(cancellationToken);
        }
        catch (Exception e)
        {
            LogSweepFailed(e);
        }
    }

    [LoggerMessage(LogLevel.Warning, "检查客户端会话时出错。")]
    private partial void LogSweepFailed(Exception exception);
}
