namespace Aglaea.Kernel.Access;

/// <summary>
/// 提供当前请求的用户。由宿主实现。
/// </summary>
public interface ICurrentUser
{
    /// <summary>
    /// 当前用户 ID。未登录时为 <c>null</c>。
    /// </summary>
    Guid? UserId { get; }
}

internal sealed class AnonymousCurrentUser : ICurrentUser
{
    public Guid? UserId => null;
}
