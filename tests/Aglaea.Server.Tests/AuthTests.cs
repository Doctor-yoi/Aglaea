using Aglaea.Testing;
using System.Net;
using System.Net.Http.Json;
using Aglaea.Kernel.Identity;
using Aglaea.Server.Auth;
using Aglaea.Server.Tests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using static Aglaea.Server.Tests.Infrastructure.AuthApi;

namespace Aglaea.Server.Tests;

public sealed class AuthTests(PostgresFixture postgres) : IAsyncDisposable
{
    private readonly AglaeaServerFactory _factory = new(postgres);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task SetupCreatesRootOnlyOnceAndRequiresSetupToken()
    {
        using var client = _factory.CreateClient();
        Assert.False((await client.GetFromJsonAsync<SetupStatus>("/api/v1/setup", Ct))!.IsInitialized);

        var wrongToken = await client.PostAsJsonAsync("/api/v1/setup",
            new SetupRequest("wrong", RootUserName, RootPassword), Ct);
        await AssertProblemAsync(wrongToken, HttpStatusCode.Forbidden, AuthErrorCodes.InvalidSetupToken);

        var weakPassword = await client.PostAsJsonAsync("/api/v1/setup",
            new SetupRequest(AglaeaServerFactory.SetupToken, RootUserName, "short"), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, weakPassword.StatusCode);

        var tokens = await SetupAsync(client);
        Assert.True((await client.GetFromJsonAsync<SetupStatus>("/api/v1/setup", Ct))!.IsInitialized);

        using var authed = _factory.CreateClient(tokens.AccessToken);
        var me = await authed.GetFromJsonAsync<CurrentUser>("/api/v1/auth/me", Ct);
        Assert.Equal(RootUserName, me!.UserName);
        Assert.Equal("管理员", me.DisplayName);
        Assert.True(me.IsRoot);

        var again = await client.PostAsJsonAsync("/api/v1/setup",
            new SetupRequest(AglaeaServerFactory.SetupToken, "another", RootPassword), Ct);
        await AssertProblemAsync(again, HttpStatusCode.Conflict, AuthErrorCodes.AlreadyInitialized);
    }

    [Fact]
    public async Task ApiRequiresAuthenticationExceptForAnonymousEndpoints()
    {
        using var client = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/system/info", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/auth/me", Ct)).StatusCode);

        using var forged = _factory.CreateClient("not-a-valid-token");
        Assert.Equal(HttpStatusCode.Unauthorized, (await forged.GetAsync("/api/v1/auth/me", Ct)).StatusCode);
    }

    [Fact]
    public async Task LoginRejectsWrongCredentialsAndRecordsLastLogin()
    {
        using var client = _factory.CreateClient();
        await SetupAsync(client);

        await AssertProblemAsync(await LoginAsync(client, RootUserName, "wrong-password"),
            HttpStatusCode.Unauthorized, AuthErrorCodes.InvalidCredentials);
        await AssertProblemAsync(await LoginAsync(client, "nobody", RootPassword),
            HttpStatusCode.Unauthorized, AuthErrorCodes.InvalidCredentials);

        var tokens = await ReadTokensAsync(await LoginAsync(client, RootUserName, RootPassword));
        using var authed = _factory.CreateClient(tokens.AccessToken);
        var me = await authed.GetFromJsonAsync<CurrentUser>("/api/v1/auth/me", Ct);
        Assert.NotNull(me!.LastLoginAt);
    }

    [Fact]
    public async Task RepeatedFailuresLockTheAccount()
    {
        using var client = _factory.CreateClient();
        await SetupAsync(client);

        for (var i = 0; i < 4; i++)
        {
            await AssertProblemAsync(await LoginAsync(client, RootUserName, "wrong-password"),
                HttpStatusCode.Unauthorized, AuthErrorCodes.InvalidCredentials);
        }

        await AssertProblemAsync(await LoginAsync(client, RootUserName, "wrong-password"),
            HttpStatusCode.Unauthorized, AuthErrorCodes.LockedOut);
        await AssertProblemAsync(await LoginAsync(client, RootUserName, RootPassword),
            HttpStatusCode.Unauthorized, AuthErrorCodes.LockedOut);
    }

    [Fact]
    public async Task RefreshIssuesNewTokensAndLogoutRevokesAllTokens()
    {
        using var client = _factory.CreateClient();
        var tokens = await SetupAsync(client);

        var refreshed = await ReadTokensAsync(await client.PostAsJsonAsync("/api/v1/auth/refresh",
            new RefreshRequest(tokens.RefreshToken), Ct));
        using var authed = _factory.CreateClient(refreshed.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await authed.GetAsync("/api/v1/auth/me", Ct)).StatusCode);

        await AssertProblemAsync(await client.PostAsJsonAsync("/api/v1/auth/refresh",
                new RefreshRequest("garbage"), Ct),
            HttpStatusCode.Unauthorized, AuthErrorCodes.InvalidRefreshToken);

        Assert.Equal(HttpStatusCode.NoContent, (await authed.PostAsync("/api/v1/auth/logout", null, Ct)).StatusCode);

        // 注销后，所有已签发的访问令牌与刷新令牌立即失效。
        Assert.Equal(HttpStatusCode.Unauthorized, (await authed.GetAsync("/api/v1/auth/me", Ct)).StatusCode);
        using var original = _factory.CreateClient(tokens.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await original.GetAsync("/api/v1/auth/me", Ct)).StatusCode);
        await AssertProblemAsync(await client.PostAsJsonAsync("/api/v1/auth/refresh",
                new RefreshRequest(refreshed.RefreshToken), Ct),
            HttpStatusCode.Unauthorized, AuthErrorCodes.InvalidRefreshToken);
    }

    [Fact]
    public async Task ChangingPasswordRevokesOldTokensAndIssuesNewOnes()
    {
        using var client = _factory.CreateClient();
        var tokens = await SetupAsync(client);
        using var authed = _factory.CreateClient(tokens.AccessToken);

        await AssertProblemAsync(await authed.PostAsJsonAsync("/api/v1/auth/password",
                new ChangePasswordRequest("wrong-password", "new-password-2"), Ct),
            HttpStatusCode.BadRequest, AuthErrorCodes.InvalidPassword);

        var newTokens = await ReadTokensAsync(await authed.PostAsJsonAsync("/api/v1/auth/password",
            new ChangePasswordRequest(RootPassword, "new-password-2"), Ct));

        Assert.Equal(HttpStatusCode.Unauthorized, (await authed.GetAsync("/api/v1/auth/me", Ct)).StatusCode);
        using var renewed = _factory.CreateClient(newTokens.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await renewed.GetAsync("/api/v1/auth/me", Ct)).StatusCode);
        await AssertProblemAsync(await LoginAsync(client, RootUserName, RootPassword),
            HttpStatusCode.Unauthorized, AuthErrorCodes.InvalidCredentials);
        await ReadTokensAsync(await LoginAsync(client, RootUserName, "new-password-2"));
    }

    [Fact]
    public async Task TwoFactorAuthenticationFlow()
    {
        using var client = _factory.CreateClient();
        var tokens = await SetupAsync(client);
        using var authed = _factory.CreateClient(tokens.AccessToken);

        var setupResponse = await authed.PostAsync("/api/v1/auth/2fa/setup", null, Ct);
        var setup = (await setupResponse.Content.ReadFromJsonAsync<TwoFactorSetup>(Ct))!;
        Assert.StartsWith("otpauth://totp/Aglaea%3Aroot?secret=", setup.AuthenticatorUri);
        // 生成密钥不会使当前令牌失效。
        Assert.Equal(HttpStatusCode.OK, (await authed.GetAsync("/api/v1/auth/me", Ct)).StatusCode);

        await AssertProblemAsync(await authed.PostAsJsonAsync("/api/v1/auth/2fa/enable",
                new EnableTwoFactorRequest("000000"), Ct),
            HttpStatusCode.BadRequest, AuthErrorCodes.InvalidTwoFactorCode);

        var enableResponse = await authed.PostAsJsonAsync("/api/v1/auth/2fa/enable",
            new EnableTwoFactorRequest(Totp.Generate(setup.SharedKey)), Ct);
        Assert.Equal(HttpStatusCode.OK, enableResponse.StatusCode);
        var recoveryCodes = (await enableResponse.Content.ReadFromJsonAsync<RecoveryCodes>(Ct))!.Codes;
        Assert.Equal(10, recoveryCodes.Count);

        // 启用两步验证后需要重新登录。
        Assert.Equal(HttpStatusCode.Unauthorized, (await authed.GetAsync("/api/v1/auth/me", Ct)).StatusCode);

        await AssertProblemAsync(await LoginAsync(client, RootUserName, RootPassword),
            HttpStatusCode.Unauthorized, AuthErrorCodes.RequiresTwoFactor);
        await AssertProblemAsync(await LoginAsync(client, RootUserName, RootPassword, code: "000000"),
            HttpStatusCode.Unauthorized, AuthErrorCodes.InvalidTwoFactorCode);
        // 密码错误时不提示需要两步验证，避免泄露账户是否启用了两步验证。
        await AssertProblemAsync(await LoginAsync(client, RootUserName, "wrong-password"),
            HttpStatusCode.Unauthorized, AuthErrorCodes.InvalidCredentials);

        var code = Totp.Generate(setup.SharedKey);
        await ReadTokensAsync(await LoginAsync(client, RootUserName, RootPassword,
            code: $"{code[..3]} {code[3..]}"));

        var withRecovery = await ReadTokensAsync(await LoginAsync(client, RootUserName, RootPassword,
            recoveryCode: recoveryCodes[0]));
        await AssertProblemAsync(await LoginAsync(client, RootUserName, RootPassword,
                recoveryCode: recoveryCodes[0]),
            HttpStatusCode.Unauthorized, AuthErrorCodes.InvalidTwoFactorCode);

        using var authed2 = _factory.CreateClient(withRecovery.AccessToken);
        var status = await authed2.GetFromJsonAsync<TwoFactorStatus>("/api/v1/auth/2fa", Ct);
        Assert.True(status!.Enabled);
        Assert.Equal(9, status.RecoveryCodesLeft);
        Assert.True((await authed2.GetFromJsonAsync<CurrentUser>("/api/v1/auth/me", Ct))!.TwoFactorEnabled);

        var regenerated = await authed2.PostAsJsonAsync("/api/v1/auth/2fa/recovery-codes",
            new PasswordConfirmationRequest(RootPassword), Ct);
        Assert.Equal(10, (await regenerated.Content.ReadFromJsonAsync<RecoveryCodes>(Ct))!.Codes.Count);
        await AssertProblemAsync(await LoginAsync(client, RootUserName, RootPassword,
                recoveryCode: recoveryCodes[1]),
            HttpStatusCode.Unauthorized, AuthErrorCodes.InvalidTwoFactorCode);

        await AssertProblemAsync(await authed2.PostAsJsonAsync("/api/v1/auth/2fa/disable",
                new PasswordConfirmationRequest("wrong-password"), Ct),
            HttpStatusCode.BadRequest, AuthErrorCodes.InvalidPassword);
        Assert.Equal(HttpStatusCode.NoContent, (await authed2.PostAsJsonAsync("/api/v1/auth/2fa/disable",
            new PasswordConfirmationRequest(RootPassword), Ct)).StatusCode);

        await ReadTokensAsync(await LoginAsync(client, RootUserName, RootPassword));
    }

    [Fact]
    public async Task DisabledUserCannotLoginAndExistingTokensAreRevoked()
    {
        using var client = _factory.CreateClient();
        await SetupAsync(client);
        await _factory.WithScopeAsync(async services =>
        {
            var userManager = services.GetRequiredService<UserManager<AglaeaUser>>();
            var result = await userManager.CreateAsync(new AglaeaUser { UserName = "teacher" }, "teacher-pass-1");
            Assert.True(result.Succeeded);
            return 0;
        });

        var tokens = await ReadTokensAsync(await LoginAsync(client, "teacher", "teacher-pass-1"));
        using var authed = _factory.CreateClient(tokens.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await authed.GetAsync("/api/v1/auth/me", Ct)).StatusCode);

        await _factory.WithScopeAsync(async services =>
        {
            var userManager = services.GetRequiredService<UserManager<AglaeaUser>>();
            var user = (await userManager.FindByNameAsync("teacher"))!;
            user.IsDisabled = true;
            return await userManager.UpdateAsync(user);
        });

        Assert.Equal(HttpStatusCode.Unauthorized, (await authed.GetAsync("/api/v1/auth/me", Ct)).StatusCode);
        await AssertProblemAsync(await LoginAsync(client, "teacher", "teacher-pass-1"),
            HttpStatusCode.Unauthorized, AuthErrorCodes.AccountDisabled);
        await AssertProblemAsync(await client.PostAsJsonAsync("/api/v1/auth/refresh",
                new RefreshRequest(tokens.RefreshToken), Ct),
            HttpStatusCode.Unauthorized, AuthErrorCodes.InvalidRefreshToken);
    }
}
