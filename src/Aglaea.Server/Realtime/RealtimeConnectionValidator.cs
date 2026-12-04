using Aglaea.Kernel.Access;
using Aglaea.Server.Auth;

namespace Aglaea.Server.Realtime;

/// <summary>
/// 定期校验实时连接：断开令牌已过期或已被吊销（安全戳变化、用户被停用或删除）的连接，并刷新其余连接的权限快照。
/// </summary>
/// <remarks>
/// 普通 API 请求在每次请求时校验令牌，而实时连接是长连接，需要由此定期校验。
/// </remarks>
internal sealed partial class RealtimeConnectionValidator(
    RealtimeConnections connections,
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    TimeProvider time,
    ILogger<RealtimeConnectionValidator> logger) : BackgroundService
{
    private TimeSpan Interval =>
        configuration.GetValue("Aglaea:Realtime:ValidationInterval", TimeSpan.FromMinutes(1));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, time);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await ValidateAllAsync(stoppingToken);
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                LogValidationFailed(e);
            }
        }
    }

    /// <summary>
    /// 校验全部连接。
    /// </summary>
    public async Task ValidateAllAsync(CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        foreach (var connection in connections.GetAll())
        {
            // 每个连接使用独立的作用域，避免 Identity 缓存的用户对象在连接之间共享。
            await using var scope = scopeFactory.CreateAsyncScope();
            var signInManager = scope.ServiceProvider.GetRequiredService<AglaeaSignInManager>();
            var user = connection.ExpiresAt <= now
                ? null
                : await signInManager.ValidateSecurityStampAsync(connection.Principal);
            if (user == null || !await signInManager.CanSignInAsync(user))
            {
                connections.Remove(connection.ConnectionId);
                connection.Abort();
                continue;
            }

            connection.Access = await scope.ServiceProvider.GetRequiredService<AccessService>()
                .GetAccessAsync(connection.UserId, cancellationToken: cancellationToken);
        }
    }

    [LoggerMessage(LogLevel.Warning, "校验实时连接时出错。")]
    private partial void LogValidationFailed(Exception exception);
}
