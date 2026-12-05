using System.Collections.Concurrent;
using System.Threading.Channels;
using Aglaea.Plugins.ClassIsland.ClientPlugins.Data;
using Aglaea.Plugins.ClassIsland.Core.ClientPlugins;
using Aglaea.PluginSdk.Clients;
using Aglaea.PluginSdk.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aglaea.Plugins.ClassIsland.ClientPlugins;

/// <summary>
/// 让在线客户端安装的客户端插件与分配保持一致：缺少的推送安装，不再分配且由本插件安装的推送卸载。
/// </summary>
/// <remarks>
/// <para>客户端上线、能力变化、移动节点或审批变化时，以及分配变化时，对相关客户端执行一次对齐。</para>
/// <para>客户端是否已安装以它上报的能力 <c>plugin:{id}@{version}</c> 为准。</para>
/// <para>已发出的指令在 <see cref="InFlightTimeout"/> 内不重发；被拒绝或校验失败的同一版本不自动重试，
/// 安装失败的在 <see cref="FailedRetryDelay"/> 后才重试；管理员可以强制重新推送。</para>
/// </remarks>
public sealed partial class ClientPluginReconciler(
    IServiceScopeFactory scopes,
    ClientPluginCatalog catalog,
    TimeProvider time,
    ILogger<ClientPluginReconciler> logger) : BackgroundService, IClientEventListener
{
    /// <summary>
    /// 已发出的指令在这段时间内没有结果时允许重发。
    /// </summary>
    public static readonly TimeSpan InFlightTimeout = TimeSpan.FromMinutes(10);

    /// <summary>
    /// 安装失败后允许自动重试的间隔。
    /// </summary>
    public static readonly TimeSpan FailedRetryDelay = TimeSpan.FromMinutes(30);

    /// <summary>
    /// 客户端会话已建立但消息流尚未连接时的重试间隔。
    /// </summary>
    internal static TimeSpan NotConnectedRetryDelay { get; set; } = TimeSpan.FromSeconds(3);

    private const int MaxNotConnectedRetries = 20;

    private readonly Channel<Request> _queue =
        Channel.CreateUnbounded<Request>(new UnboundedChannelOptions { SingleReader = true });

    private readonly ConcurrentDictionary<Guid, int> _retries = new();

    /// <summary>
    /// 请求对齐一个客户端。
    /// </summary>
    /// <param name="clientId">客户端 ID。</param>
    /// <param name="force">忽略重发间隔，重新推送未完成的安装。</param>
    public void Enqueue(Guid clientId, bool force = false) => _queue.Writer.TryWrite(new Request(clientId, force));

    /// <inheritdoc />
    public ValueTask OnClientEventAsync(ClientEvent clientEvent, CancellationToken cancellationToken)
    {
        switch (clientEvent.Kind)
        {
            case ClientEventKind.Online or ClientEventKind.Updated or ClientEventKind.Moved
                or ClientEventKind.ApprovalChanged:
                _retries.TryRemove(clientEvent.ClientId, out _);
                Enqueue(clientEvent.ClientId);
                break;
            case ClientEventKind.Removed or ClientEventKind.Merged:
                _queue.Writer.TryWrite(new Request(clientEvent.ClientId, false, Remove: true));
                break;
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var request in _queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                if (request.Remove)
                {
                    await scope.ServiceProvider.GetRequiredService<ClientPluginsDbContext>().Installations
                        .Where(i => i.ClientId == request.ClientId).ExecuteDeleteAsync(stoppingToken);
                    continue;
                }

                if (!await ReconcileAsync(scope.ServiceProvider, request.ClientId, request.Force, stoppingToken))
                {
                    ScheduleRetry(request);
                }
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                LogReconcileFailed(e, request.ClientId);
            }
        }
    }

    /// <summary>
    /// 对齐一个客户端。有指令因客户端尚未连接消息流而没能发出时返回 false。
    /// </summary>
    internal async Task<bool> ReconcileAsync(IServiceProvider services, Guid clientId, bool force,
        CancellationToken cancellationToken)
    {
        var clients = services.GetRequiredService<IClientDirectory>();
        var client = await clients.GetAsync(clientId, cancellationToken);
        if (client is not { ApprovalState: ClientApprovalState.Approved, IsOnline: true })
        {
            return true;
        }

        var db = services.GetRequiredService<ClientPluginsDbContext>();
        var desired = await GetDesiredPluginIdsAsync(services, db, client, cancellationToken);
        var installations = await db.Installations.Where(i => i.ClientId == clientId)
            .ToDictionaryAsync(i => i.PluginId, StringComparer.Ordinal, cancellationToken);
        var delivery = services.GetServices<IClientPluginDelivery>()
            .FirstOrDefault(d => d.BindingId == client.BindingId);
        var canInstall = delivery != null &&
                         ClientCapabilities.Satisfies(client.Capabilities, ClientCapabilities.PluginInstall);
        var now = time.GetUtcNow();
        var allSent = true;

        foreach (var pluginId in desired)
        {
            if (catalog.Get(pluginId) is not { Package: var package })
            {
                continue;
            }

            installations.TryGetValue(pluginId, out var installation);
            if (installation == null)
            {
                installation = new ClientPluginInstallation { ClientId = clientId, PluginId = pluginId };
                db.Installations.Add(installation);
            }

            if (client.Capabilities.Contains(ClientCapabilities.Plugin(pluginId, package.Version)))
            {
                Set(installation, package.Version, ClientPluginInstallState.Installed, null, now);
                continue;
            }

            // 已安装的插件从客户端能力中消失：客户端本地卸载了它。
            if (installation.Version == package.Version &&
                installation.State is ClientPluginInstallState.Installed or ClientPluginInstallState.RemovedByClient &&
                !force)
            {
                Set(installation, package.Version, ClientPluginInstallState.RemovedByClient, null, now);
                continue;
            }

            if (UnsupportedReason(client, package, delivery, canInstall) is { } reason)
            {
                Set(installation, package.Version, ClientPluginInstallState.Unsupported, reason, now);
                continue;
            }

            if (!force && installation.Version == package.Version && ShouldWait(installation, now))
            {
                continue;
            }

            var requestId = Guid.NewGuid().ToString("N");
            if (await delivery!.SendAsync(client.Cuid, new ClientPluginOperation(requestId, pluginId, package),
                    cancellationToken))
            {
                Set(installation, package.Version, ClientPluginInstallState.Sent, null, now);
                installation.RequestId = requestId;
                LogInstallSent(pluginId, package.Version, clientId);
            }
            else
            {
                allSent = false;
            }
        }

        foreach (var installation in installations.Values.Where(i => !desired.Contains(i.PluginId)))
        {
            var present = ClientCapabilities.Satisfies(client.Capabilities, $"plugin:{installation.PluginId}");
            var installedByUs = installation.State is not (ClientPluginInstallState.Unsupported
                or ClientPluginInstallState.Declined or ClientPluginInstallState.VerificationFailed);
            if (!present || !installedByUs || !canInstall)
            {
                // 客户端上已没有该插件，或从未由本插件安装：只清理记录。
                if (!present || !installedByUs)
                {
                    db.Installations.Remove(installation);
                }

                continue;
            }

            if (!force && installation.State == ClientPluginInstallState.Uninstalling &&
                now - installation.UpdatedAt < InFlightTimeout)
            {
                continue;
            }

            var requestId = Guid.NewGuid().ToString("N");
            if (await delivery!.SendAsync(client.Cuid, new ClientPluginOperation(requestId, installation.PluginId, null),
                    cancellationToken))
            {
                Set(installation, installation.Version, ClientPluginInstallState.Uninstalling, null, now);
                installation.RequestId = requestId;
                LogUninstallSent(installation.PluginId, clientId);
            }
            else
            {
                allSent = false;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        if (allSent)
        {
            _retries.TryRemove(clientId, out _);
        }

        return allSent;
    }

    /// <summary>
    /// 分配到客户端本身及其所在节点、各级上级节点的客户端插件。
    /// </summary>
    internal static async Task<HashSet<string>> GetDesiredPluginIdsAsync(IServiceProvider services,
        ClientPluginsDbContext db, ClientSnapshot client, CancellationToken cancellationToken)
    {
        var path = await services.GetRequiredService<IOrgDirectory>()
            .GetPathAsync(client.OrgNodeId, cancellationToken);
        var nodeIds = path.Select(n => n.Id).ToList();
        var pluginIds = await db.Assignments.AsNoTracking()
            .Where(a => a.TargetType == ClientPluginTargetType.OrgNode && nodeIds.Contains(a.TargetId) ||
                        a.TargetType == ClientPluginTargetType.Client && a.TargetId == client.ClientId)
            .Select(a => a.PluginId).Distinct().ToListAsync(cancellationToken);
        return pluginIds.ToHashSet(StringComparer.Ordinal);
    }

    private static string? UnsupportedReason(ClientSnapshot client, ClientPluginPackage package,
        IClientPluginDelivery? delivery, bool canInstall)
    {
        if (delivery == null)
        {
            return "客户端使用的协议不支持安装插件，需要使用 v3 协议连接。";
        }

        if (!canInstall)
        {
            return "客户端不支持由集控安装插件。";
        }

        if (package.MinClientVersion is { } min && client.Info?.ClientVersion is { } current &&
            Version.TryParse(min, out var minVersion) && Version.TryParse(current, out var currentVersion) &&
            currentVersion < minVersion)
        {
            return $"需要 ClassIsland {min} 或更高版本。";
        }

        return null;
    }

    private static bool ShouldWait(ClientPluginInstallation installation, DateTimeOffset now) =>
        installation.State switch
        {
            ClientPluginInstallState.Sent or ClientPluginInstallState.WaitingConfirmation =>
                now - installation.UpdatedAt < InFlightTimeout,
            // 等待重启时不重发，客户端重启后上报能力即完成。
            ClientPluginInstallState.PendingRestart => true,
            ClientPluginInstallState.Declined or ClientPluginInstallState.VerificationFailed => true,
            ClientPluginInstallState.Failed => now - installation.UpdatedAt < FailedRetryDelay,
            _ => false,
        };

    private static void Set(ClientPluginInstallation installation, string version, ClientPluginInstallState state,
        string? message, DateTimeOffset now)
    {
        if (installation.Version == version && installation.State == state && installation.Message == message)
        {
            return;
        }

        installation.Version = version;
        installation.State = state;
        installation.Message = message;
        installation.UpdatedAt = now;
    }

    private void ScheduleRetry(Request request)
    {
        var attempts = _retries.AddOrUpdate(request.ClientId, 1, (_, n) => n + 1);
        if (attempts > MaxNotConnectedRetries)
        {
            _retries.TryRemove(request.ClientId, out _);
            return;
        }

        _ = Task.Delay(NotConnectedRetryDelay, time).ContinueWith(_ => _queue.Writer.TryWrite(request),
            TaskScheduler.Default);
    }

    [LoggerMessage(LogLevel.Information, "已向客户端 {ClientId} 发送安装客户端插件 {PluginId} {Version} 的指令。")]
    private partial void LogInstallSent(string pluginId, string version, Guid clientId);

    [LoggerMessage(LogLevel.Information, "已向客户端 {ClientId} 发送卸载客户端插件 {PluginId} 的指令。")]
    private partial void LogUninstallSent(string pluginId, Guid clientId);

    [LoggerMessage(LogLevel.Error, "对齐客户端 {ClientId} 的客户端插件时出错。")]
    private partial void LogReconcileFailed(Exception exception, Guid clientId);

    private sealed record Request(Guid ClientId, bool Force, bool Remove = false);
}
