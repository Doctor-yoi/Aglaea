namespace Aglaea.Kernel.Auditing;

/// <summary>
/// 一条操作日志。
/// </summary>
public class OperationLog
{
    public const int MaxUserNameLength = 256;
    public const int MaxSourceLength = 128;
    public const int MaxActionLength = 128;
    public const int MaxPathLength = 512;
    public const int MaxTargetTypeLength = 64;
    public const int MaxTargetIdLength = 128;
    public const int MaxSummaryLength = 500;
    public const int MaxUserAgentLength = 256;

    /// <summary>
    /// 来源为内核时的 <see cref="Source"/>。
    /// </summary>
    public const string KernelSource = "kernel";

    public Guid Id { get; set; }

    /// <summary>
    /// 操作时间（请求开始的时间）。
    /// </summary>
    public DateTimeOffset Timestamp { get; set; }

    /// <summary>
    /// 操作者 ID。不设外键，用户被删除后日志仍然保留。登录失败等情况下为 <c>null</c>。
    /// </summary>
    public Guid? UserId { get; set; }

    /// <summary>
    /// 操作者用户名（记录时的快照）。登录失败时为尝试登录的用户名。
    /// </summary>
    public string? UserName { get; set; }

    /// <summary>
    /// 来源：<see cref="KernelSource"/> 或插件 ID。
    /// </summary>
    public string Source { get; set; } = KernelSource;

    /// <summary>
    /// 操作，取端点名称（如 <c>ApproveClient</c>），端点没有名称时为路由模板。
    /// </summary>
    public string Action { get; set; } = "";

    /// <summary>
    /// HTTP 方法。
    /// </summary>
    public string Method { get; set; } = "";

    /// <summary>
    /// 请求路径，不含查询字符串。
    /// </summary>
    public string Path { get; set; } = "";

    /// <summary>
    /// 响应状态码。
    /// </summary>
    public int StatusCode { get; set; }

    /// <summary>
    /// 是否成功（状态码为 2xx）。
    /// </summary>
    public bool Succeeded { get; set; }

    /// <summary>
    /// 操作涉及的节点。
    /// </summary>
    public Guid? OrgNodeId { get; set; }

    /// <summary>
    /// 操作对象类型。
    /// </summary>
    public string? TargetType { get; set; }

    /// <summary>
    /// 操作对象 ID。
    /// </summary>
    public string? TargetId { get; set; }

    /// <summary>
    /// 操作说明。
    /// </summary>
    public string? Summary { get; set; }

    /// <summary>
    /// 路由参数（JSON 对象）。
    /// </summary>
    public string? RouteValues { get; set; }

    /// <summary>
    /// 客户端 IP。
    /// </summary>
    public string? RemoteIp { get; set; }

    /// <summary>
    /// User-Agent。
    /// </summary>
    public string? UserAgent { get; set; }

    /// <summary>
    /// 处理耗时（毫秒）。
    /// </summary>
    public int DurationMs { get; set; }
}
