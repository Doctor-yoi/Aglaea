namespace Aglaea.PluginSdk.Auditing;

/// <summary>
/// 当前请求的操作日志。在端点中通过依赖注入获取，用于补充日志内容。
/// </summary>
/// <remarks>
/// 宿主自动记录管理用户发起的写操作（POST、PUT、PATCH、DELETE），包括插件端点：记录操作者、端点、路由参数、
/// 结果与耗时，不记录请求体。端点可以通过此接口补充操作对象与所属节点，或在不需要记录时跳过。
/// </remarks>
public interface IOperationLogScope
{
    /// <summary>
    /// 操作涉及的组织树节点。
    /// </summary>
    Guid? OrgNodeId { get; set; }

    /// <summary>
    /// 操作对象的类型，如 <c>client</c>。默认取请求路径 <c>/api/v1/</c> 之后的第一段。
    /// </summary>
    string? TargetType { get; set; }

    /// <summary>
    /// 操作对象的 ID。默认取路由参数 <c>id</c>。
    /// </summary>
    string? TargetId { get; set; }

    /// <summary>
    /// 面向管理员的操作说明。默认取端点的摘要（<c>WithSummary</c>）。不要包含密码等敏感信息。
    /// </summary>
    string? Summary { get; set; }

    /// <summary>
    /// 不记录此请求。
    /// </summary>
    void Suppress();
}
