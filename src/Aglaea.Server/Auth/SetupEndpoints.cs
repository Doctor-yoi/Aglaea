using Aglaea.Kernel.Data;
using Aglaea.Kernel.Identity;
using Aglaea.Server.Auditing;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Server.Auth;

/// <summary>
/// 首次启动初始化（OOBE）端点。
/// </summary>
public static class SetupEndpoints
{
    public static void MapSetupEndpoints(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/setup").WithTags("Setup").AllowAnonymous();

        group.MapGet("/", async (AglaeaDbContext db) =>
                TypedResults.Ok(new SetupStatus(await IsInitializedAsync(db))))
            .WithName("GetSetupStatus").WithSummary("获取初始化状态");
        group.MapPost("/", SetupAsync).WithName("Setup")
            .WithSummary("初始化").WithDescription("创建 root 用户并登录。只能在尚未初始化时调用。")
            .Produces<AccessTokenResponse>();
    }

    /// <summary>
    /// 如果服务器尚未初始化，在日志中输出初始化令牌。
    /// </summary>
    public static async Task LogSetupTokenIfUninitializedAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        if (await IsInitializedAsync(scope.ServiceProvider.GetRequiredService<AglaeaDbContext>()))
        {
            return;
        }

        var tokens = app.Services.GetRequiredService<SetupTokenProvider>();
        if (tokens.IsConfigured)
        {
            app.Logger.LogWarning("Aglaea 尚未初始化。请在 Web 界面中使用配置项 {Key} 中的初始化令牌创建 root 用户。",
                SetupTokenProvider.ConfigurationKey);
        }
        else
        {
            app.Logger.LogWarning("Aglaea 尚未初始化。请在 Web 界面中使用初始化令牌 {SetupToken} 创建 root 用户。" +
                                  "此令牌在每次启动时重新生成。", tokens.Token);
        }
    }

    private static Task<bool> IsInitializedAsync(AglaeaDbContext db) => db.Users.AnyAsync(u => u.IsRoot);

    private static async Task<Results<EmptyHttpResult, ProblemHttpResult, ValidationProblem>> SetupAsync(
        SetupRequest request, AglaeaDbContext db, SetupTokenProvider setupTokens,
        UserManager<AglaeaUser> userManager, AglaeaSignInManager signInManager, OperationLogScope operationLog)
    {
        operationLog.RecordAnonymous(null, request.UserName);
        if (await IsInitializedAsync(db))
        {
            return AuthProblems.Conflict(AuthErrorCodes.AlreadyInitialized, "服务器已经初始化。");
        }

        if (!setupTokens.Validate(request.SetupToken))
        {
            return AuthProblems.Create(StatusCodes.Status403Forbidden, AuthErrorCodes.InvalidSetupToken,
                "初始化令牌错误。");
        }

        var user = new AglaeaUser
        {
            UserName = request.UserName,
            DisplayName = string.IsNullOrWhiteSpace(request.DisplayName) ? request.UserName : request.DisplayName,
            IsRoot = true,
        };
        IdentityResult result;
        try
        {
            result = await userManager.CreateAsync(user, request.Password);
        }
        catch (DbUpdateException)
        {
            // 并发初始化时，root 用户的唯一索引保证只有一个请求成功。
            return AuthProblems.Conflict(AuthErrorCodes.AlreadyInitialized, "服务器已经初始化。");
        }

        if (!result.Succeeded)
        {
            return result.ToValidationProblem();
        }

        operationLog.RecordAnonymous(user.Id, user.UserName);
        await signInManager.SignInAsync(user, isPersistent: false);
        return TypedResults.Empty;
    }
}
