using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Aglaea.Server.Auth;
using Microsoft.AspNetCore.Authentication.BearerToken;

namespace Aglaea.Server.Tests.Infrastructure;

/// <summary>
/// 调用认证相关 API 的辅助方法。
/// </summary>
internal static class AuthApi
{
    public const string RootUserName = "root";
    public const string RootPassword = "aglaea-root-1";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task<AccessTokenResponse> SetupAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/v1/setup",
            new SetupRequest(AglaeaServerFactory.SetupToken, RootUserName, RootPassword, "管理员"), Ct);
        return await ReadTokensAsync(response);
    }

    public static Task<HttpResponseMessage> LoginAsync(HttpClient client, string userName, string password,
        string? code = null, string? recoveryCode = null) =>
        client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(userName, password, code, recoveryCode), Ct);

    public static async Task<AccessTokenResponse> ReadTokensAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var tokens = await response.Content.ReadFromJsonAsync<AccessTokenResponse>(Ct);
        Assert.False(string.IsNullOrEmpty(tokens!.AccessToken));
        return tokens;
    }

    /// <summary>
    /// 断言响应是带有指定错误代码的 ProblemDetails。
    /// </summary>
    public static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(code, json.RootElement.GetProperty("code").GetString());
    }
}
