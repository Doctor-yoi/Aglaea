using Microsoft.AspNetCore.Http.HttpResults;

namespace Aglaea.Server.Auth;

/// <summary>
/// 认证相关错误的机器可读代码，放在 ProblemDetails 的 <c>code</c> 扩展字段中。
/// </summary>
public static class AuthErrorCodes
{
    public const string InvalidCredentials = "invalid_credentials";
    public const string RequiresTwoFactor = "requires_two_factor";
    public const string InvalidTwoFactorCode = "invalid_two_factor_code";
    public const string LockedOut = "locked_out";
    public const string AccountDisabled = "account_disabled";
    public const string InvalidRefreshToken = "invalid_refresh_token";
    public const string InvalidPassword = "invalid_password";
    public const string TwoFactorAlreadyEnabled = "two_factor_already_enabled";
    public const string TwoFactorNotEnabled = "two_factor_not_enabled";
    public const string AlreadyInitialized = "already_initialized";
    public const string InvalidSetupToken = "invalid_setup_token";
}

internal static class AuthProblems
{
    public static ProblemHttpResult Create(int statusCode, string code, string title) =>
        TypedResults.Problem(
            statusCode: statusCode,
            title: title,
            extensions: new Dictionary<string, object?> { ["code"] = code });

    public static ProblemHttpResult Unauthorized(string code, string title) =>
        Create(StatusCodes.Status401Unauthorized, code, title);

    public static ProblemHttpResult BadRequest(string code, string title) =>
        Create(StatusCodes.Status400BadRequest, code, title);

    public static ProblemHttpResult Conflict(string code, string title) =>
        Create(StatusCodes.Status409Conflict, code, title);
}
