using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aglaea.Kernel.Auditing;

/// <summary>
/// 每天删除超过保留期限的操作日志。保留天数由配置 <c>Aglaea:OperationLog:RetentionDays</c> 指定，默认 365 天，
/// 为 0 时永久保留。
/// </summary>
public sealed partial class OperationLogRetentionService(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    TimeProvider time,
    ILogger<OperationLogRetentionService> logger) : BackgroundService
{
    private const int DefaultRetentionDays = 365;

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromDays(1), time);
        do
        {
            try
            {
                await CleanupAsync(stoppingToken);
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                LogCleanupFailed(e);
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>
    /// 删除超过保留期限的日志。
    /// </summary>
    /// <returns>删除的条数。</returns>
    public async Task<int> CleanupAsync(CancellationToken cancellationToken = default)
    {
        var days = configuration.GetValue("Aglaea:OperationLog:RetentionDays", DefaultRetentionDays);
        if (days <= 0)
        {
            return 0;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var deleted = await scope.ServiceProvider.GetRequiredService<OperationLogService>()
            .DeleteOlderThanAsync(time.GetUtcNow().AddDays(-days), cancellationToken);
        if (deleted > 0)
        {
            LogDeleted(deleted, days);
        }

        return deleted;
    }

    [LoggerMessage(LogLevel.Information, "已删除 {Count} 条超过 {Days} 天的操作日志。")]
    private partial void LogDeleted(int count, int days);

    [LoggerMessage(LogLevel.Warning, "清理操作日志时出错。")]
    private partial void LogCleanupFailed(Exception exception);
}
