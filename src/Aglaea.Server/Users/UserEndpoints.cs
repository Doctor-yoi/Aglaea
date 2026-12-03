using Aglaea.Kernel.Access;
using Aglaea.Kernel.Identity;
using Aglaea.Kernel.Organization;
using Aglaea.PluginSdk;
using Aglaea.Server.Auth;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Server.Users;

/// <summary>
/// 用户管理端点。
/// </summary>
/// <remarks>
/// 创建用户需要管理用户的全局权限。管理已有用户（修改、停用、重置密码、解锁、重置两步验证、删除）还要求目标用户的每项授权
/// 都是操作者可以授予的，因此不能管理权限不低于自己的用户；root 用户不能被他人管理，用户也不能通过这些接口管理自己。
/// </remarks>
public static class UserEndpoints
{
    public static void MapUserEndpoints(this IEndpointRouteBuilder api)
    {
        var users = api.MapGroup("/users").WithTags("Users");
        users.MapGet("/", ListUsersAsync).WithName("ListUsers")
            .WithSummary("获取用户列表").WithDescription("需要管理用户的全局权限，或在任一节点上拥有授予角色的权限。");
        users.MapPost("/", CreateUserAsync).WithName("CreateUser").WithSummary("创建用户");
        users.MapPut("/{id:guid}", UpdateUserAsync).WithName("UpdateUser").WithSummary("修改用户");
        users.MapPost("/{id:guid}/disable", DisableUserAsync).WithName("DisableUser")
            .WithSummary("停用用户").WithDescription("停用后该用户已签发的令牌立即失效。");
        users.MapPost("/{id:guid}/enable", EnableUserAsync).WithName("EnableUser").WithSummary("启用用户");
        users.MapPost("/{id:guid}/reset-password", ResetPasswordAsync).WithName("ResetUserPassword")
            .WithSummary("重置密码").WithDescription("重置后该用户已签发的令牌立即失效，并解除登录锁定。");
        users.MapPost("/{id:guid}/unlock", UnlockUserAsync).WithName("UnlockUser").WithSummary("解除登录锁定");
        users.MapPost("/{id:guid}/reset-2fa", ResetTwoFactorAsync).WithName("ResetUserTwoFactor")
            .WithSummary("重置两步验证").WithDescription("用于用户丢失验证器设备的情况。");
        users.MapDelete("/{id:guid}", DeleteUserAsync).WithName("DeleteUser").WithSummary("删除用户");
    }

    private static async Task<Ok<List<UserDto>>> ListUsersAsync(UserManager<AglaeaUser> userManager,
        AccessControl access, TimeProvider time, CancellationToken cancellationToken)
    {
        var actor = await access.GetAccessAsync(cancellationToken);
        if (!actor.Has(KernelPermissions.UsersManage, OrgNode.RootPath)
            && !actor.IsRoot && !actor.Grants.Any(g => g.Allows(KernelPermissions.RolesAssign)))
        {
            throw AccessDenied();
        }

        var now = time.GetUtcNow();
        var users = await userManager.Users.AsNoTracking()
            .OrderByDescending(u => u.IsRoot).ThenBy(u => u.UserName)
            .ToListAsync(cancellationToken);
        return TypedResults.Ok(users.Select(u => UserDto.From(u, now)).ToList());
    }

    private static async Task<Results<Created<UserDto>, ValidationProblem>> CreateUserAsync(CreateUserRequest request,
        UserManager<AglaeaUser> userManager, AccessControl access, TimeProvider time,
        CancellationToken cancellationToken)
    {
        await access.EnsureGlobalPermissionAsync(KernelPermissions.UsersManage, cancellationToken);
        var user = new AglaeaUser
        {
            UserName = request.UserName,
            DisplayName = ValidateDisplayName(request.DisplayName, request.UserName),
        };
        var result = await userManager.CreateAsync(user, request.Password);
        if (!result.Succeeded)
        {
            return result.ToValidationProblem();
        }

        return TypedResults.Created($"/api/v1/users/{user.Id}", UserDto.From(user, time.GetUtcNow()));
    }

    private static async Task<Ok<UserDto>> UpdateUserAsync(Guid id, UpdateUserRequest request,
        UserManager<AglaeaUser> userManager, AccessControl access, AccessService accessService, TimeProvider time,
        CancellationToken cancellationToken)
    {
        var user = await FindManageableUserAsync(id, userManager, access, accessService, cancellationToken);
        user.DisplayName = ValidateDisplayName(request.DisplayName, user.UserName!);
        EnsureSucceeded(await userManager.UpdateAsync(user));
        return TypedResults.Ok(UserDto.From(user, time.GetUtcNow()));
    }

    private static async Task<NoContent> DisableUserAsync(Guid id, UserManager<AglaeaUser> userManager,
        AccessControl access, AccessService accessService, CancellationToken cancellationToken)
    {
        var user = await FindManageableUserAsync(id, userManager, access, accessService, cancellationToken);
        user.IsDisabled = true;
        EnsureSucceeded(await userManager.UpdateAsync(user));
        EnsureSucceeded(await userManager.UpdateSecurityStampAsync(user));
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> EnableUserAsync(Guid id, UserManager<AglaeaUser> userManager,
        AccessControl access, AccessService accessService, CancellationToken cancellationToken)
    {
        var user = await FindManageableUserAsync(id, userManager, access, accessService, cancellationToken);
        user.IsDisabled = false;
        EnsureSucceeded(await userManager.UpdateAsync(user));
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ValidationProblem>> ResetPasswordAsync(Guid id,
        ResetPasswordRequest request, UserManager<AglaeaUser> userManager, AccessControl access,
        AccessService accessService, CancellationToken cancellationToken)
    {
        var user = await FindManageableUserAsync(id, userManager, access, accessService, cancellationToken);
        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var result = await userManager.ResetPasswordAsync(user, token, request.NewPassword);
        if (!result.Succeeded)
        {
            return result.ToValidationProblem();
        }

        await UnlockAsync(user, userManager);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> UnlockUserAsync(Guid id, UserManager<AglaeaUser> userManager,
        AccessControl access, AccessService accessService, CancellationToken cancellationToken)
    {
        var user = await FindManageableUserAsync(id, userManager, access, accessService, cancellationToken);
        await UnlockAsync(user, userManager);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> ResetTwoFactorAsync(Guid id, UserManager<AglaeaUser> userManager,
        AccessControl access, AccessService accessService, CancellationToken cancellationToken)
    {
        var user = await FindManageableUserAsync(id, userManager, access, accessService, cancellationToken);
        EnsureSucceeded(await userManager.SetTwoFactorEnabledAsync(user, false));
        EnsureSucceeded(await userManager.ResetAuthenticatorKeyAsync(user));
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> DeleteUserAsync(Guid id, UserManager<AglaeaUser> userManager,
        AccessControl access, AccessService accessService, CancellationToken cancellationToken)
    {
        var user = await FindManageableUserAsync(id, userManager, access, accessService, cancellationToken);
        EnsureSucceeded(await userManager.DeleteAsync(user));
        return TypedResults.NoContent();
    }

    /// <summary>
    /// 查找操作者可以管理的用户。
    /// </summary>
    private static async Task<AglaeaUser> FindManageableUserAsync(Guid id, UserManager<AglaeaUser> userManager,
        AccessControl access, AccessService accessService, CancellationToken cancellationToken)
    {
        var actor = await access.GetAccessAsync(cancellationToken);
        await access.EnsureGlobalPermissionAsync(KernelPermissions.UsersManage, cancellationToken);
        var user = await userManager.FindByIdAsync(id.ToString())
                   ?? throw new DomainException(DomainErrorKind.NotFound, "user_not_found", "用户不存在。");
        if (user.Id == access.UserId)
        {
            throw new DomainException(DomainErrorKind.Invalid, "user_self_management",
                "不能通过用户管理修改自己的账户，请使用个人设置。");
        }

        // 已停用用户的授权同样计入，防止通过启用一个更高权限的已停用用户来越权。
        var target = await accessService.GetAccessAsync(user.Id, includeDisabled: true, cancellationToken);
        if (!actor.CanManage(target, OrgNode.RootPath))
        {
            throw user.IsRoot
                ? new DomainException(DomainErrorKind.Forbidden, "user_root_immutable", "不能管理 root 用户。")
                : AccessDenied("不能管理权限不低于自己的用户。");
        }

        return user;
    }

    private static async Task UnlockAsync(AglaeaUser user, UserManager<AglaeaUser> userManager)
    {
        EnsureSucceeded(await userManager.SetLockoutEndDateAsync(user, null));
        EnsureSucceeded(await userManager.ResetAccessFailedCountAsync(user));
    }

    private static string ValidateDisplayName(string? displayName, string userName)
    {
        displayName = string.IsNullOrWhiteSpace(displayName) ? userName : displayName.Trim();
        if (displayName.Length > 64)
        {
            throw new DomainException(DomainErrorKind.Invalid, "user_display_name_invalid", "显示名称不能超过 64 个字符。");
        }

        return displayName;
    }

    private static void EnsureSucceeded(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));
        }
    }

    private static DomainException AccessDenied(string message = "没有权限执行此操作。") =>
        new(DomainErrorKind.Forbidden, "access_denied", message);
}
