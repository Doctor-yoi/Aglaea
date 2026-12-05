using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Aglaea.Plugins.ClassIsland.Policies;

/// <summary>
/// 生成 ClassIsland 的凭据字符串。
/// </summary>
/// <remarks>
/// 凭据字符串是凭据（<c>ClassIsland.Models.Authorize.Credential</c>）JSON 的 Base64。密码认证方式保存
/// UTF-8 密码字节加 16 字节随机盐的 SHA-256（Base64）与盐，与客户端的 <c>PasswordAuthorizeProvider</c> 一致。
/// </remarks>
public static class ClassIslandCredentials
{
    /// <summary>
    /// 密码认证方式的 ID。
    /// </summary>
    public const string PasswordProviderId = "classisland.authProviders.password";

    /// <summary>
    /// 生成只包含一个密码认证方式的凭据字符串。
    /// </summary>
    public static string CreatePassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = SHA256.HashData([.. Encoding.UTF8.GetBytes(password), .. salt]);
        var credential = new Credential([
            new CredentialItem(PasswordProviderId, new PasswordSettings(Convert.ToBase64String(hash), salt)),
        ]);
        return Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(credential));
    }

    /// <summary>
    /// 校验密码是否与凭据字符串中的某个密码认证方式匹配。
    /// </summary>
    public static bool VerifyPassword(string credentialString, string password)
    {
        var credential = JsonSerializer.Deserialize<Credential>(Convert.FromBase64String(credentialString));
        return credential?.Items.Any(i => i.ProviderId == PasswordProviderId && i.ProviderSettings is { } s &&
            Convert.ToBase64String(SHA256.HashData([.. Encoding.UTF8.GetBytes(password), .. s.PasswordSalt])) ==
            s.PasswordHash) == true;
    }

    // 属性名与客户端的模型一致（PascalCase）。
    private sealed record Credential(List<CredentialItem> Items);

    private sealed record CredentialItem(string ProviderId, PasswordSettings? ProviderSettings)
    {
        public string CustomName { get; init; } = "";

        public bool IsCustomNameEnabled { get; init; }
    }

    private sealed record PasswordSettings(string PasswordHash, byte[] PasswordSalt);
}
