namespace Aglaea.PluginSdk;

/// <summary>
/// 领域错误的类别，决定返回给调用方的 HTTP 状态码。
/// </summary>
public enum DomainErrorKind
{
    /// <summary>
    /// 请求无效（400）。
    /// </summary>
    Invalid,

    /// <summary>
    /// 对象不存在（404）。
    /// </summary>
    NotFound,

    /// <summary>
    /// 与当前状态冲突（409）。
    /// </summary>
    Conflict,

    /// <summary>
    /// 无权执行（403）。
    /// </summary>
    Forbidden,
}

/// <summary>
/// 内核与插件服务抛出的业务错误。宿主将其转换为带有 <see cref="Code"/> 的 ProblemDetails。
/// </summary>
/// <param name="kind">错误类别。</param>
/// <param name="code">机器可读的错误代码，如 <c>org_node_not_found</c>。</param>
/// <param name="message">面向用户的错误信息。</param>
public class DomainException(DomainErrorKind kind, string code, string message) : Exception(message)
{
    /// <summary>
    /// 错误类别。
    /// </summary>
    public DomainErrorKind Kind { get; } = kind;

    /// <summary>
    /// 机器可读的错误代码。
    /// </summary>
    public string Code { get; } = code;
}
