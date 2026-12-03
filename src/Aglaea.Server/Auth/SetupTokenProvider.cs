using System.Security.Cryptography;
using System.Text;

namespace Aglaea.Server.Auth;

/// <summary>
/// 初始化令牌。创建 root 用户时必须提供，防止在管理员完成初始化之前被他人抢先创建 root 用户。
/// </summary>
/// <remarks>
/// 可以通过配置项 <c>Aglaea:SetupToken</c> 预先指定（便于自动化部署），否则在每次启动时随机生成并输出到日志中。
/// </remarks>
public sealed class SetupTokenProvider
{
    public const string ConfigurationKey = "Aglaea:SetupToken";

    public SetupTokenProvider(IConfiguration configuration)
    {
        var configured = configuration[ConfigurationKey];
        IsConfigured = !string.IsNullOrWhiteSpace(configured);
        Token = IsConfigured ? configured! : Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
    }

    /// <summary>
    /// 初始化令牌。
    /// </summary>
    public string Token { get; }

    /// <summary>
    /// 令牌是否来自配置。
    /// </summary>
    public bool IsConfigured { get; }

    /// <summary>
    /// 以固定时间比较令牌。
    /// </summary>
    public bool Validate(string? token) =>
        token != null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(token),
            Encoding.UTF8.GetBytes(Token));
}
