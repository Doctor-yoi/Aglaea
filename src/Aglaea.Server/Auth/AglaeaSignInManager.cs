using Aglaea.Kernel.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Aglaea.Server.Auth;

/// <summary>
/// 使用 Bearer 令牌登录，并拒绝已停用用户的登录管理器。
/// </summary>
public sealed class AglaeaSignInManager : SignInManager<AglaeaUser>
{
    public AglaeaSignInManager(
        UserManager<AglaeaUser> userManager,
        IHttpContextAccessor contextAccessor,
        IUserClaimsPrincipalFactory<AglaeaUser> claimsFactory,
        IOptions<IdentityOptions> optionsAccessor,
        ILogger<SignInManager<AglaeaUser>> logger,
        IAuthenticationSchemeProvider schemes,
        IUserConfirmation<AglaeaUser> confirmation)
        : base(userManager, contextAccessor, claimsFactory, optionsAccessor, logger, schemes, confirmation)
    {
        AuthenticationScheme = IdentityConstants.BearerScheme;
    }

    /// <inheritdoc />
    public override async Task<bool> CanSignInAsync(AglaeaUser user) =>
        !user.IsDisabled && await base.CanSignInAsync(user);
}
