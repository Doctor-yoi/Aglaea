using Aglaea.Kernel.Access;
using Aglaea.Kernel.Identity;
using Microsoft.AspNetCore.Identity;

namespace Aglaea.Server.Auth;

/// <summary>
/// 从当前 HTTP 请求中获取已认证的用户。
/// </summary>
internal sealed class HttpContextCurrentUser(IHttpContextAccessor contextAccessor, UserManager<AglaeaUser> userManager)
    : ICurrentUser
{
    public Guid? UserId =>
        contextAccessor.HttpContext?.User is { Identity.IsAuthenticated: true } principal
        && Guid.TryParse(userManager.GetUserId(principal), out var id)
            ? id
            : null;
}
