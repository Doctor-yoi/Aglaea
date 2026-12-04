using Aglaea.PluginSdk.Auditing;

namespace Aglaea.Server.Auditing;

/// <summary>
/// 当前请求的操作日志内容。
/// </summary>
internal sealed class OperationLogScope : IOperationLogScope
{
    public Guid? OrgNodeId { get; set; }

    public string? TargetType { get; set; }

    public string? TargetId { get; set; }

    public string? Summary { get; set; }

    public bool IsSuppressed { get; private set; }

    /// <summary>
    /// 即使请求未经管理用户认证也记录（如登录）。
    /// </summary>
    public bool Force { get; private set; }

    /// <summary>
    /// 覆盖操作者（如登录时尚未认证的用户）。
    /// </summary>
    public Guid? UserId { get; private set; }

    public string? UserName { get; private set; }

    public void Suppress() => IsSuppressed = true;

    /// <summary>
    /// 记录一次未经认证的操作，并指定操作者。
    /// </summary>
    public void RecordAnonymous(Guid? userId, string? userName)
    {
        Force = true;
        UserId = userId;
        UserName = userName;
    }
}
