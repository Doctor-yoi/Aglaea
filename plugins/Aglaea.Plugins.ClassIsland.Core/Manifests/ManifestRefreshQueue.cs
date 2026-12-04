using System.Threading.Channels;
using Aglaea.Plugins.ClassIsland.Core.Commands;
using Aglaea.Plugins.ClassIsland.Core.Data;
using Aglaea.PluginSdk.Clients;
using ClassIsland.Shared.Protobuf.Enum;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aglaea.Plugins.ClassIsland.Core.Manifests;

/// <summary>
/// 配置变更后重新计算受影响的在线客户端的清单，版本变化时推送 <see cref="CommandTypes.DataUpdated"/>。
/// </summary>
/// <remarks>离线客户端在下次拉取清单时重新计算。</remarks>
public sealed class ManifestRefreshQueue(IServiceScopeFactory scopeFactory, ILogger<ManifestRefreshQueue> logger)
    : BackgroundService, IClientEventListener
{
    private readonly Channel<Request> _channel = Channel.CreateUnbounded<Request>();

    /// <summary>
    /// 刷新分配给某个目标的配置所影响的客户端：节点（含子树）中的在线客户端，或单个客户端。
    /// </summary>
    public void Enqueue(ConfigTargetType targetType, Guid targetId) =>
        _channel.Writer.TryWrite(new Request(targetType, targetId, false));

    /// <inheritdoc />
    public ValueTask OnClientEventAsync(ClientEvent clientEvent, CancellationToken cancellationToken)
    {
        switch (clientEvent.Kind)
        {
            case ClientEventKind.Moved or ClientEventKind.Merged or ClientEventKind.ApprovalChanged:
                _channel.Writer.TryWrite(new Request(ConfigTargetType.Client, clientEvent.ClientId, false));
                break;
            case ClientEventKind.Online:
                // 客户端可能在离线期间错过了推送：重新上线时总是通知，客户端只会拉取版本更新的数据源。
                _channel.Writer.TryWrite(new Request(ConfigTargetType.Client, clientEvent.ClientId, true));
                break;
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// 处理队列中当前所有请求。供测试使用。
    /// </summary>
    internal async Task DrainAsync(CancellationToken cancellationToken)
    {
        while (_channel.Reader.TryRead(out var request))
        {
            await ProcessAsync(request, cancellationToken);
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var request in _channel.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await ProcessAsync(request, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "刷新 {TargetType} {TargetId} 的集控清单时发生错误。", request.TargetType,
                    request.TargetId);
            }
        }
    }

    private async Task ProcessAsync(Request request, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var directory = services.GetRequiredService<IClientDirectory>();
        IReadOnlyList<ClientSnapshot> clients = request.TargetType == ConfigTargetType.OrgNode
            ? await directory.ListAsync(new ClientSelector([request.TargetId], Online: true), cancellationToken)
            : await directory.GetAsync(request.TargetId, cancellationToken) is { IsOnline: true } online
                ? [online]
                : [];

        var manifests = services.GetRequiredService<ManifestService>();
        var sender = services.GetRequiredService<ClassIslandCommandSender>();
        foreach (var client in clients)
        {
            var snapshot = await manifests.RefreshAsync(client.ClientId, client.OrgNodeId, cancellationToken);
            if (snapshot.Changed || request.AlwaysNotify)
            {
                await sender.SendAsync(client.Cuid, CommandTypes.DataUpdated, cancellationToken: cancellationToken);
            }
        }
    }

    private sealed record Request(ConfigTargetType TargetType, Guid TargetId, bool AlwaysNotify);
}
