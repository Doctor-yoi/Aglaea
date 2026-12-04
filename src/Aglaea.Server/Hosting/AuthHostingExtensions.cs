using Aglaea.Kernel.Access;
using Aglaea.Kernel.Data;
using Aglaea.Kernel.Identity;
using Aglaea.Server.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aglaea.Server.Hosting;

/// <summary>
/// 将认证接入 ASP.NET 宿主。
/// </summary>
public static class AuthHostingExtensions
{
    /// <summary>
    /// 注册 Identity 与 Bearer 令牌认证。不注册任何 Cookie 认证方案，因此不受 CSRF 影响。
    /// </summary>
    public static void AddAglaeaAuth(this IHostApplicationBuilder builder)
    {
        var services = builder.Services;
        services.AddProblemDetails();
        services.AddHttpContextAccessor();
        services.TryAddSingleton(TimeProvider.System);

        // 默认方案在 Bearer 令牌认证的基础上校验安全戳；登录时直接向 Bearer 方案签发令牌。
        services.AddAuthentication(AglaeaAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, AglaeaAuthenticationHandler>(AglaeaAuthenticationHandler.SchemeName, null)
            .AddBearerToken(IdentityConstants.BearerScheme, options =>
            {
                options.BearerTokenExpiration = TimeSpan.FromMinutes(30);
                options.RefreshTokenExpiration = TimeSpan.FromDays(14);
                options.Events = new BearerTokenEvents
                {
                    // 浏览器建立 WebSocket 连接时不能设置请求头，实时连接允许通过查询参数传递访问令牌。
                    OnMessageReceived = context =>
                    {
                        if (context.Request.Path.StartsWithSegments(RealtimeHostingExtensions.HubPath)
                            && context.Request.Query["access_token"] is [{ Length: > 0 } token])
                        {
                            context.Token = token;
                        }

                        return Task.CompletedTask;
                    },
                };
            });
        services.AddAuthorization();

        services.AddIdentityCore<AglaeaUser>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequireUppercase = false;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.SignIn.RequireConfirmedAccount = false;
            })
            .AddSignInManager<AglaeaSignInManager>()
            .AddEntityFrameworkStores<AglaeaDbContext>()
            .AddDefaultTokenProviders();

        services.AddSingleton<SetupTokenProvider>();
        services.AddScoped<ICurrentUser, HttpContextCurrentUser>();
    }
}
