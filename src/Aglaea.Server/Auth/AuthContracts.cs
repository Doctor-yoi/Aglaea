namespace Aglaea.Server.Auth;

/// <summary>
/// 登录请求。启用了两步验证的用户需要同时提供验证器代码或恢复代码。
/// </summary>
/// <param name="UserName">用户名。</param>
/// <param name="Password">密码。</param>
/// <param name="TwoFactorCode">验证器应用生成的 6 位代码。</param>
/// <param name="TwoFactorRecoveryCode">恢复代码。每个恢复代码只能使用一次。</param>
public record LoginRequest(string UserName, string Password, string? TwoFactorCode = null,
    string? TwoFactorRecoveryCode = null);

/// <summary>
/// 刷新令牌请求。
/// </summary>
/// <param name="RefreshToken">登录或上次刷新时获得的刷新令牌。</param>
public record RefreshRequest(string RefreshToken);

/// <summary>
/// 修改密码请求。
/// </summary>
/// <param name="CurrentPassword">当前密码。</param>
/// <param name="NewPassword">新密码。</param>
public record ChangePasswordRequest(string CurrentPassword, string NewPassword);

/// <summary>
/// 需要重新输入密码确认的请求。
/// </summary>
/// <param name="Password">当前密码。</param>
public record PasswordConfirmationRequest(string Password);

/// <summary>
/// 启用两步验证请求。
/// </summary>
/// <param name="Code">验证器应用生成的 6 位代码。</param>
public record EnableTwoFactorRequest(string Code);

/// <summary>
/// 当前登录的用户。
/// </summary>
public record CurrentUser(
    Guid Id,
    string UserName,
    string DisplayName,
    bool IsRoot,
    bool TwoFactorEnabled,
    DateTimeOffset? LastLoginAt);

/// <summary>
/// 两步验证状态。
/// </summary>
/// <param name="Enabled">是否已启用两步验证。</param>
/// <param name="RecoveryCodesLeft">剩余可用的恢复代码数量。</param>
public record TwoFactorStatus(bool Enabled, int RecoveryCodesLeft);

/// <summary>
/// 设置验证器应用所需的信息。
/// </summary>
/// <param name="SharedKey">共享密钥，可以手动输入验证器应用。</param>
/// <param name="AuthenticatorUri">otpauth URI，可以生成二维码供验证器应用扫描。</param>
public record TwoFactorSetup(string SharedKey, string AuthenticatorUri);

/// <summary>
/// 新生成的恢复代码。只返回一次，请提示用户妥善保存。
/// </summary>
public record RecoveryCodes(IReadOnlyList<string> Codes);

/// <summary>
/// 初始化状态。
/// </summary>
/// <param name="IsInitialized">是否已创建 root 用户。</param>
public record SetupStatus(bool IsInitialized);

/// <summary>
/// 初始化请求：创建 root 用户。
/// </summary>
/// <param name="SetupToken">初始化令牌。未初始化时，服务器启动时会在日志中输出此令牌。</param>
/// <param name="UserName">root 用户的用户名。</param>
/// <param name="Password">root 用户的密码。</param>
/// <param name="DisplayName">root 用户的显示名称。</param>
public record SetupRequest(string SetupToken, string UserName, string Password, string? DisplayName = null);
