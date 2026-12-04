using System.Collections.Concurrent;
using ClassIsland.Shared.Protobuf.Command;
using ClassIsland.Shared.Protobuf.Enum;
using Microsoft.Extensions.DependencyInjection;

namespace Aglaea.Plugins.ClassIsland.Core.Commands;

/// <summary>
/// 请求在线客户端上传配置（设置、档案、日志等），并等待客户端通过绑定上传结果。
/// </summary>
public sealed class ClientConfigRequests(IServiceScopeFactory scopeFactory)
{
    private readonly ConcurrentDictionary<string, PendingRequest> _pending = new(StringComparer.Ordinal);

    /// <summary>
    /// 请求客户端上传配置。
    /// </summary>
    /// <returns>客户端上传的内容（JSON）。客户端不在线时返回 null。</returns>
    /// <exception cref="TimeoutException">客户端在超时时间内没有上传。</exception>
    public async Task<string?> RequestAsync(Guid cuid, ConfigTypes configType, TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        var requestId = Guid.NewGuid().ToString();
        var pending = new PendingRequest(cuid);
        _pending[requestId] = pending;
        try
        {
            await using (var scope = scopeFactory.CreateAsyncScope())
            {
                var sender = scope.ServiceProvider.GetRequiredService<ClassIslandCommandSender>();
                if (!await sender.SendAsync(cuid, CommandTypes.GetClientConfig,
                        new GetClientConfig { RequestGuid = requestId, ConfigType = configType }, cancellationToken))
                {
                    return null;
                }
            }

            return await pending.Completion.Task.WaitAsync(timeout, cancellationToken);
        }
        finally
        {
            _pending.TryRemove(requestId, out _);
        }
    }

    /// <summary>
    /// 客户端上传了配置。只接受该客户端自己的请求。
    /// </summary>
    /// <returns>是否有对应的请求。</returns>
    public bool Complete(Guid cuid, string requestId, string payload) =>
        _pending.TryGetValue(requestId, out var pending) && pending.Cuid == cuid &&
        pending.Completion.TrySetResult(payload);

    private sealed record PendingRequest(Guid Cuid)
    {
        public TaskCompletionSource<string> Completion { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
