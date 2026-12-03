using Aglaea.Kernel.Access;
using Aglaea.Kernel.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace Aglaea.Server.Tests.Infrastructure;

/// <summary>
/// 直接通过服务准备测试数据。
/// </summary>
internal static class TestData
{
    private static readonly UserAccess RootActor = new(Guid.Empty, true, []);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static Task<Guid> CreateUserAsync(this AglaeaServerFactory factory, string userName, string password) =>
        factory.WithScopeAsync(async services =>
        {
            var user = new AglaeaUser { UserName = userName, DisplayName = userName };
            var result = await services.GetRequiredService<UserManager<AglaeaUser>>().CreateAsync(user, password);
            Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(e => e.Description)));
            return user.Id;
        });

    /// <summary>
    /// 创建一个包含指定权限的角色，并在节点上授予用户。
    /// </summary>
    public static Task<Guid> GrantAsync(this AglaeaServerFactory factory, Guid userId, Guid orgNodeId,
        params string[] permissions) =>
        factory.WithScopeAsync(async services =>
        {
            var roles = services.GetRequiredService<RoleService>();
            var role = await roles.CreateRoleAsync(RootActor, "role-" + Guid.NewGuid().ToString("N")[..8], null,
                permissions, Ct);
            await roles.AssignAsync(RootActor, userId, role.Id, orgNodeId, Ct);
            return role.Id;
        });

    /// <summary>
    /// 创建用户并登录，返回带有访问令牌的客户端。
    /// </summary>
    public static async Task<(Guid UserId, HttpClient Client)> CreateUserClientAsync(this AglaeaServerFactory factory,
        string userName)
    {
        const string password = "user-password-1";
        var userId = await factory.CreateUserAsync(userName, password);
        using var anonymous = factory.CreateClient();
        var tokens = await AuthApi.ReadTokensAsync(await AuthApi.LoginAsync(anonymous, userName, password));
        return (userId, factory.CreateClient(tokens.AccessToken));
    }
}
