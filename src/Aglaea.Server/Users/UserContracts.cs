using Aglaea.Kernel.Identity;

namespace Aglaea.Server.Users;

/// <summary>
/// 用户。
/// </summary>
/// <param name="IsLockedOut">是否因登录失败次数过多而被暂时锁定。</param>
public record UserDto(
    Guid Id,
    string UserName,
    string DisplayName,
    bool IsRoot,
    bool IsDisabled,
    bool TwoFactorEnabled,
    bool IsLockedOut,
    DateTimeOffset? LastLoginAt,
    DateTimeOffset CreatedAt)
{
    internal static UserDto From(AglaeaUser user, DateTimeOffset now) =>
        new(user.Id, user.UserName!, user.DisplayName, user.IsRoot, user.IsDisabled, user.TwoFactorEnabled,
            user.LockoutEnd > now, user.LastLoginAt, user.CreatedAt);
}

/// <summary>
/// 创建用户请求。
/// </summary>
public record CreateUserRequest(string UserName, string Password, string? DisplayName = null);

/// <summary>
/// 修改用户请求。
/// </summary>
public record UpdateUserRequest(string DisplayName);

/// <summary>
/// 重置密码请求。
/// </summary>
public record ResetPasswordRequest(string NewPassword);
