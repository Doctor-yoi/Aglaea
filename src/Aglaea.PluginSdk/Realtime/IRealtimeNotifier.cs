namespace Aglaea.PluginSdk.Realtime;

/// <summary>
/// 向已连接的 Web 用户实时推送事件。
/// </summary>
/// <remarks>
/// 事件只推送给在任一指定节点上拥有指定权限的用户，权限按组织树范围求值。Web 端通过
/// <c>/api/v1/realtime</c> 上的 SignalR 连接接收，客户端方法名为 <c>event</c>，参数为
/// <c>{ type, data }</c>。连接登记完成后服务器调用 Web 端的 <c>ready</c> 方法，Web 端应在此之后加载数据。
/// 推送是尽力而为的：断线期间的事件不会补发，Web 端重连并收到 <c>ready</c> 后应重新加载数据。
/// </remarks>
public interface IRealtimeNotifier
{
    /// <summary>
    /// 推送事件。
    /// </summary>
    /// <param name="type">事件类型。插件应以插件 ID 为前缀，如 <c>my.plugin.task-finished</c>。</param>
    /// <param name="orgNodeIds">事件涉及的节点。</param>
    /// <param name="permission">接收者需要在任一节点上拥有的权限。</param>
    /// <param name="data">事件数据，以 JSON 序列化。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    Task PublishAsync(string type, IReadOnlyCollection<Guid> orgNodeIds, string permission, object? data,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// <see cref="IRealtimeNotifier"/> 的扩展方法。
/// </summary>
public static class RealtimeNotifierExtensions
{
    /// <summary>
    /// 推送只涉及一个节点的事件。
    /// </summary>
    public static Task PublishAsync(this IRealtimeNotifier notifier, string type, Guid orgNodeId, string permission,
        object? data, CancellationToken cancellationToken = default) =>
        notifier.PublishAsync(type, [orgNodeId], permission, data, cancellationToken);
}
