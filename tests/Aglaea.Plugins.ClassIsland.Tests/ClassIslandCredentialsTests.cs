using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aglaea.Plugins.ClassIsland.Policies;

namespace Aglaea.Plugins.ClassIsland.Tests;

public sealed class ClassIslandCredentialsTests
{
    [Fact]
    public void CreatePassword_MatchesClientFormat()
    {
        var credential = ClassIslandCredentials.CreatePassword("密码 123");

        // 按客户端 AuthorizeService 与 PasswordAuthorizeProvider 的方式解析和校验。
        using var json = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(credential)));
        var item = Assert.Single(json.RootElement.GetProperty("Items").EnumerateArray());
        Assert.Equal("classisland.authProviders.password", item.GetProperty("ProviderId").GetString());
        Assert.Equal("", item.GetProperty("CustomName").GetString());
        Assert.False(item.GetProperty("IsCustomNameEnabled").GetBoolean());
        var settings = item.GetProperty("ProviderSettings");
        var salt = settings.GetProperty("PasswordSalt").GetBytesFromBase64();
        Assert.Equal(16, salt.Length);
        var expected = SHA256.HashData([.. Encoding.UTF8.GetBytes("密码 123"), .. salt]);
        Assert.Equal(Convert.ToBase64String(expected), settings.GetProperty("PasswordHash").GetString());
    }

    [Fact]
    public void VerifyPassword_ChecksPassword()
    {
        var credential = ClassIslandCredentials.CreatePassword("secret");

        Assert.True(ClassIslandCredentials.VerifyPassword(credential, "secret"));
        Assert.False(ClassIslandCredentials.VerifyPassword(credential, "Secret"));
    }

    [Fact]
    public void CreatePassword_UsesRandomSalt()
    {
        Assert.NotEqual(ClassIslandCredentials.CreatePassword("same"), ClassIslandCredentials.CreatePassword("same"));
    }
}
