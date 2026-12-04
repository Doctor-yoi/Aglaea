using System.Security.Claims;
using Aglaea.Kernel.Identity;
using Aglaea.Server.Auditing;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Aglaea.Server.Auth;

/// <summary>
/// 登录、令牌、密码与两步验证端点。
/// </summary>
public static class AuthEndpoints
{
    private const string Issuer = "Aglaea";
    private const int RecoveryCodeCount = 10;

    public static void MapAuthEndpoints(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/auth").WithTags("Auth");

        group.MapPost("/login", LoginAsync).AllowAnonymous().WithName("Login")
            .WithSummary("登录").Produces<AccessTokenResponse>();
        group.MapPost("/refresh", RefreshAsync).AllowAnonymous().WithName("RefreshToken")
            .WithSummary("刷新访问令牌").Produces<AccessTokenResponse>();
        group.MapPost("/logout", LogoutAsync).WithName("Logout")
            .WithSummary("注销").WithDescription("使当前用户在所有设备上签发的令牌全部失效。");
        group.MapGet("/me", GetCurrentUserAsync).WithName("GetCurrentUser").WithSummary("获取当前用户");
        group.MapPost("/password", ChangePasswordAsync).WithName("ChangePassword")
            .WithSummary("修改密码").WithDescription("修改成功后其它设备上的令牌全部失效，并为当前设备签发新令牌。")
            .Produces<AccessTokenResponse>();

        var twoFactor = group.MapGroup("/2fa");
        twoFactor.MapGet("/", GetTwoFactorStatusAsync).WithName("GetTwoFactorStatus").WithSummary("获取两步验证状态");
        twoFactor.MapPost("/setup", SetupTwoFactorAsync).WithName("SetupTwoFactor")
            .WithSummary("生成验证器密钥").WithDescription("生成新的验证器密钥。只能在未启用两步验证时调用。");
        twoFactor.MapPost("/enable", EnableTwoFactorAsync).WithName("EnableTwoFactor")
            .WithSummary("启用两步验证").WithDescription("启用后返回恢复代码，并使当前用户的所有令牌失效，需要重新登录。");
        twoFactor.MapPost("/disable", DisableTwoFactorAsync).WithName("DisableTwoFactor")
            .WithSummary("停用两步验证").WithDescription("停用后当前用户的所有令牌失效，需要重新登录。");
        twoFactor.MapPost("/recovery-codes", RegenerateRecoveryCodesAsync).WithName("RegenerateRecoveryCodes")
            .WithSummary("重新生成恢复代码").WithDescription("旧的恢复代码全部失效。");
    }

    private static async Task<Results<EmptyHttpResult, ProblemHttpResult>> LoginAsync(
        LoginRequest request, AglaeaSignInManager signInManager, UserManager<AglaeaUser> userManager,
        TimeProvider time, OperationLogScope operationLog)
    {
        var user = await userManager.FindByNameAsync(request.UserName);
        // 登录请求未经认证，显式记录，便于追查失败的登录尝试。
        operationLog.RecordAnonymous(user?.Id, user?.UserName ?? request.UserName);
        if (user == null)
        {
            return AuthProblems.Unauthorized(AuthErrorCodes.InvalidCredentials, "用户名或密码错误。");
        }

        var result = await signInManager.PasswordSignInAsync(user, request.Password, isPersistent: false,
            lockoutOnFailure: true);
        if (result.RequiresTwoFactor)
        {
            if (!string.IsNullOrEmpty(request.TwoFactorCode))
            {
                result = await signInManager.TwoFactorAuthenticatorSignInAsync(
                    NormalizeCode(request.TwoFactorCode), isPersistent: false, rememberClient: false);
            }
            else if (!string.IsNullOrEmpty(request.TwoFactorRecoveryCode))
            {
                // 恢复代码形如 XXXXX-XXXXX，按原样比较，只去掉首尾空白。
                result = await signInManager.TwoFactorRecoveryCodeSignInAsync(
                    request.TwoFactorRecoveryCode.Trim());
            }
            else
            {
                return AuthProblems.Unauthorized(AuthErrorCodes.RequiresTwoFactor, "需要两步验证代码。");
            }

            if (!result.Succeeded && !result.IsLockedOut)
            {
                return AuthProblems.Unauthorized(AuthErrorCodes.InvalidTwoFactorCode, "两步验证代码错误。");
            }
        }

        if (result.IsLockedOut)
        {
            return AuthProblems.Unauthorized(AuthErrorCodes.LockedOut, "登录失败次数过多，账户已被暂时锁定。");
        }

        if (result.IsNotAllowed)
        {
            return AuthProblems.Unauthorized(AuthErrorCodes.AccountDisabled, "账户已被停用。");
        }

        if (!result.Succeeded)
        {
            return AuthProblems.Unauthorized(AuthErrorCodes.InvalidCredentials, "用户名或密码错误。");
        }

        // 登录成功时令牌已经写入响应。
        user.LastLoginAt = time.GetUtcNow();
        await userManager.UpdateAsync(user);
        return TypedResults.Empty;
    }

    private static async Task<Results<SignInHttpResult, ProblemHttpResult>> RefreshAsync(
        RefreshRequest request, AglaeaSignInManager signInManager,
        IOptionsMonitor<BearerTokenOptions> bearerTokenOptions, TimeProvider time)
    {
        var protector = bearerTokenOptions.Get(IdentityConstants.BearerScheme).RefreshTokenProtector;
        var ticket = protector.Unprotect(request.RefreshToken);
        if (ticket?.Properties.ExpiresUtc is not { } expiresUtc || time.GetUtcNow() >= expiresUtc
            || await signInManager.ValidateSecurityStampAsync(ticket.Principal) is not { } user
            || !await signInManager.CanSignInAsync(user))
        {
            return AuthProblems.Unauthorized(AuthErrorCodes.InvalidRefreshToken, "刷新令牌无效或已过期，请重新登录。");
        }

        var principal = await signInManager.CreateUserPrincipalAsync(user);
        return TypedResults.SignIn(principal, authenticationScheme: IdentityConstants.BearerScheme);
    }

    private static async Task<NoContent> LogoutAsync(ClaimsPrincipal principal,
        UserManager<AglaeaUser> userManager)
    {
        var user = await GetUserAsync(principal, userManager);
        await userManager.UpdateSecurityStampAsync(user);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<CurrentUser>> GetCurrentUserAsync(ClaimsPrincipal principal,
        UserManager<AglaeaUser> userManager)
    {
        var user = await GetUserAsync(principal, userManager);
        return TypedResults.Ok(new CurrentUser(user.Id, user.UserName!, user.DisplayName, user.IsRoot,
            user.TwoFactorEnabled, user.LastLoginAt));
    }

    private static async Task<Results<EmptyHttpResult, ProblemHttpResult, ValidationProblem>> ChangePasswordAsync(
        ChangePasswordRequest request, ClaimsPrincipal principal, UserManager<AglaeaUser> userManager,
        AglaeaSignInManager signInManager)
    {
        var user = await GetUserAsync(principal, userManager);
        var result = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
        {
            return result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.PasswordMismatch))
                ? AuthProblems.BadRequest(AuthErrorCodes.InvalidPassword, "当前密码错误。")
                : result.ToValidationProblem();
        }

        await signInManager.SignInAsync(user, isPersistent: false);
        return TypedResults.Empty;
    }

    private static async Task<Ok<TwoFactorStatus>> GetTwoFactorStatusAsync(ClaimsPrincipal principal,
        UserManager<AglaeaUser> userManager)
    {
        var user = await GetUserAsync(principal, userManager);
        return TypedResults.Ok(new TwoFactorStatus(user.TwoFactorEnabled,
            await userManager.CountRecoveryCodesAsync(user)));
    }

    private static async Task<Results<Ok<TwoFactorSetup>, ProblemHttpResult>> SetupTwoFactorAsync(
        ClaimsPrincipal principal, UserManager<AglaeaUser> userManager, IUserStore<AglaeaUser> userStore,
        CancellationToken cancellationToken)
    {
        var user = await GetUserAsync(principal, userManager);
        if (user.TwoFactorEnabled)
        {
            return AuthProblems.Conflict(AuthErrorCodes.TwoFactorAlreadyEnabled, "已经启用了两步验证。");
        }

        // UserManager.ResetAuthenticatorKeyAsync 会更新安全戳，导致当前令牌失效。两步验证尚未启用时，
        // 替换待确认的密钥不影响账户安全，因此直接写入密钥而不更新安全戳。
        await ((IUserAuthenticatorKeyStore<AglaeaUser>)userStore).SetAuthenticatorKeyAsync(user,
            userManager.GenerateNewAuthenticatorKey(), cancellationToken);
        await userManager.UpdateAsync(user);

        var key = (await userManager.GetAuthenticatorKeyAsync(user))!;
        var label = Uri.EscapeDataString($"{Issuer}:{user.UserName}");
        var uri = $"otpauth://totp/{label}?secret={key}&issuer={Issuer}&digits=6";
        return TypedResults.Ok(new TwoFactorSetup(key, uri));
    }

    private static async Task<Results<Ok<RecoveryCodes>, ProblemHttpResult>> EnableTwoFactorAsync(
        EnableTwoFactorRequest request, ClaimsPrincipal principal, UserManager<AglaeaUser> userManager)
    {
        var user = await GetUserAsync(principal, userManager);
        if (user.TwoFactorEnabled)
        {
            return AuthProblems.Conflict(AuthErrorCodes.TwoFactorAlreadyEnabled, "已经启用了两步验证。");
        }

        if (await userManager.GetAuthenticatorKeyAsync(user) == null
            || !await userManager.VerifyTwoFactorTokenAsync(user,
                userManager.Options.Tokens.AuthenticatorTokenProvider, NormalizeCode(request.Code)))
        {
            return AuthProblems.BadRequest(AuthErrorCodes.InvalidTwoFactorCode, "验证代码错误。");
        }

        var codes = await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount);
        await userManager.SetTwoFactorEnabledAsync(user, true);
        return TypedResults.Ok(new RecoveryCodes(codes!.ToList()));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DisableTwoFactorAsync(
        PasswordConfirmationRequest request, ClaimsPrincipal principal, UserManager<AglaeaUser> userManager,
        AglaeaSignInManager signInManager)
    {
        var user = await GetUserAsync(principal, userManager);
        if (await ConfirmPasswordAsync(user, request.Password, signInManager) is { } problem)
        {
            return problem;
        }

        if (!user.TwoFactorEnabled)
        {
            return AuthProblems.Conflict(AuthErrorCodes.TwoFactorNotEnabled, "尚未启用两步验证。");
        }

        await userManager.SetTwoFactorEnabledAsync(user, false);
        await userManager.ResetAuthenticatorKeyAsync(user);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<RecoveryCodes>, ProblemHttpResult>> RegenerateRecoveryCodesAsync(
        PasswordConfirmationRequest request, ClaimsPrincipal principal, UserManager<AglaeaUser> userManager,
        AglaeaSignInManager signInManager)
    {
        var user = await GetUserAsync(principal, userManager);
        if (await ConfirmPasswordAsync(user, request.Password, signInManager) is { } problem)
        {
            return problem;
        }

        if (!user.TwoFactorEnabled)
        {
            return AuthProblems.Conflict(AuthErrorCodes.TwoFactorNotEnabled, "尚未启用两步验证。");
        }

        var codes = await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount);
        return TypedResults.Ok(new RecoveryCodes(codes!.ToList()));
    }

    /// <summary>
    /// 校验敏感操作前重新输入的密码。密码错误计入登录失败次数。
    /// </summary>
    private static async Task<ProblemHttpResult?> ConfirmPasswordAsync(AglaeaUser user, string password,
        AglaeaSignInManager signInManager)
    {
        var result = await signInManager.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);
        if (result.IsLockedOut)
        {
            return AuthProblems.Unauthorized(AuthErrorCodes.LockedOut, "密码错误次数过多，账户已被暂时锁定。");
        }

        return result.Succeeded ? null : AuthProblems.BadRequest(AuthErrorCodes.InvalidPassword, "密码错误。");
    }

    /// <summary>
    /// 获取当前用户。安全戳已由 <see cref="AglaeaAuthenticationHandler"/> 校验，且上下文中已有该用户的实体，不会再次查询数据库。
    /// </summary>
    private static async Task<AglaeaUser> GetUserAsync(ClaimsPrincipal principal, UserManager<AglaeaUser> userManager) =>
        await userManager.GetUserAsync(principal)
        ?? throw new InvalidOperationException("已认证的请求中找不到当前用户。");

    /// <summary>
    /// 去掉验证器代码中用户可能输入的空格与连字符。
    /// </summary>
    private static string NormalizeCode(string code) => code.Replace(" ", "").Replace("-", "");

    internal static ValidationProblem ToValidationProblem(this IdentityResult result) =>
        TypedResults.ValidationProblem(result.Errors
            .GroupBy(e => e.Code)
            .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray()));
}
