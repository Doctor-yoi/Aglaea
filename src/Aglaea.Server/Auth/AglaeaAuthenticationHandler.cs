using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Aglaea.Server.Auth;

/// <summary>
/// 默认认证方案：使用 Bearer 令牌认证，并在每个请求中校验安全戳与用户状态。
/// </summary>
/// <remarks>
/// Bearer 访问令牌本身是无状态的。用户修改密码、注销、启停两步验证、被停用或被删除后安全戳随之变化，
/// 此处使这些令牌立即失效（返回 401），而不是等到令牌过期。
/// </remarks>
internal sealed class AglaeaAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    AglaeaSignInManager signInManager)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Aglaea";

    private static readonly object UserAuthenticatedKey = new();

    /// <summary>
    /// 判断当前请求是否由管理用户的访问令牌认证（而不是客户端绑定等其它方式）。
    /// </summary>
    public static bool IsUserAuthenticated(HttpContext context) => context.Items.ContainsKey(UserAuthenticatedKey);

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var result = await Context.AuthenticateAsync(IdentityConstants.BearerScheme);
        if (!result.Succeeded)
        {
            return result;
        }

        var user = await signInManager.ValidateSecurityStampAsync(result.Principal);
        if (user == null || !await signInManager.CanSignInAsync(user))
        {
            return AuthenticateResult.Fail("令牌已失效。");
        }

        Context.Items[UserAuthenticatedKey] = true;
        return AuthenticateResult.Success(new AuthenticationTicket(result.Principal, result.Properties, Scheme.Name));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties) =>
        Context.ChallengeAsync(IdentityConstants.BearerScheme, properties);

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties) =>
        Context.ForbidAsync(IdentityConstants.BearerScheme, properties);
}
