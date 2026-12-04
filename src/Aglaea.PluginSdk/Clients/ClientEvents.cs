namespace Aglaea.PluginSdk.Clients;

/// <summary>
/// 客户端事件类型。
/// </summary>
public enum ClientEventKind
{
    /// <summary>
    /// 新客户端注册。
    /// </summary>
    Registered,

    /// <summary>
    /// 客户端信息、能力、显示名称等更新。
    /// </summary>
    Updated,

    /// <summary>
    /// 客户端上线（会话打开）。
    /// </summary>
    Online,

    /// <summary>
    /// 客户端离线（会话关闭）。<see cref="ClientEvent.SessionId"/> 为被关闭的会话。
    /// </summary>
    Offline,

    /// <summary>
    /// 审批状态变化。
    /// </summary>
    ApprovalChanged,

    /// <summary>
    /// 客户端移动到其它节点。
    /// </summary>
    Moved,

    /// <summary>
    /// 客户端被删除或注销。
    /// </summary>
    Removed,

    /// <summary>
    /// 客户端被合并到另一个客户端（如重装后 CUID 变化）。插件应将属于 <see cref="ClientEvent.ClientId"/> 的数据迁移到
    /// <see cref="ClientEvent.MergedIntoClientId"/>。
    /// </summary>
    Merged,
}

/// <summary>
/// 客户端事件。
/// </summary>
/// <param name="Kind">事件类型。</param>
/// <param name="ClientId">客户端 ID。</param>
/// <param name="Cuid">客户端唯一 ID。</param>
/// <param name="OrgNodeId">客户端（事件发生后）所属的节点 ID。</param>
/// <param name="SessionId">与事件相关的会话 ID。</param>
/// <param name="MergedIntoClientId">合并的目标客户端 ID。</param>
/// <param name="PreviousOrgNodeId">
/// 客户端事件发生前所属的节点 ID。只在 <see cref="ClientEventKind.Moved"/> 与 <see cref="ClientEventKind.Merged"/>
/// （目标客户端被移动）时提供，便于通知原节点的查看者。
/// </param>
public record ClientEvent(
    ClientEventKind Kind,
    Guid ClientId,
    Guid Cuid,
    Guid OrgNodeId,
    Guid? SessionId = null,
    Guid? MergedIntoClientId = null,
    Guid? PreviousOrgNodeId = null);

/// <summary>
/// 客户端事件监听器。以单例注册到服务容器即可收到所有客户端事件。
/// </summary>
/// <remarks>
/// 事件按发生顺序在后台依次分发，不阻塞绑定的调用。监听器中的异常会被记录并忽略。
/// 需要作用域服务（如数据库上下文）的监听器应自行创建服务作用域。
/// </remarks>
public interface IClientEventListener
{
    /// <summary>
    /// 处理客户端事件。
    /// </summary>
    ValueTask OnClientEventAsync(ClientEvent clientEvent, CancellationToken cancellationToken);
}
