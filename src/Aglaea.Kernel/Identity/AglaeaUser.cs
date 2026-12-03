using Microsoft.AspNetCore.Identity;

namespace Aglaea.Kernel.Identity;

/// <summary>
/// 管理后台用户。
/// </summary>
public class AglaeaUser : IdentityUser<Guid>
{
    /// <summary>
    /// 显示名称。
    /// </summary>
    public string DisplayName { get; set; } = "";

    /// <summary>
    /// 是否为 root 用户。root 用户在首次启动时创建，全局唯一，拥有全部权限且不能被删除或停用。
    /// </summary>
    public bool IsRoot { get; set; }

    /// <summary>
    /// 是否已停用。已停用的用户不能登录，已签发的令牌也会立即失效。
    /// </summary>
    public bool IsDisabled { get; set; }

    /// <summary>
    /// 创建时间。
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// 最近一次登录的时间。
    /// </summary>
    public DateTimeOffset? LastLoginAt { get; set; }
}
