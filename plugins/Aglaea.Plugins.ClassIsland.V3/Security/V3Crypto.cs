using System.Security.Cryptography;
using System.Text;

namespace Aglaea.Plugins.ClassIsland.V3.Security;

/// <summary>
/// v3 协议的签名约定：ECDSA P-256 + SHA-256，IEEE P1363 格式；签名内容为用途前缀（UTF-8）后接二进制数据。
/// </summary>
public static class V3Crypto
{
    /// <summary>
    /// 签名长度（r‖s）。
    /// </summary>
    public const int SignatureLength = 64;

    /// <summary>
    /// 随机数长度。
    /// </summary>
    public const int NonceLength = 32;

    /// <summary>
    /// 注册签名内容。
    /// </summary>
    public static byte[] RegisterPayload(Guid cuid, ReadOnlySpan<byte> clientPublicKey) =>
        Payload($"classisland-v3-register:{cuid:D}:", clientPublicKey);

    /// <summary>
    /// 服务器身份签名内容。
    /// </summary>
    public static byte[] ServerPayload(Guid cuid, ReadOnlySpan<byte> nonce) =>
        Payload($"classisland-v3-server:{cuid:D}:", nonce);

    /// <summary>
    /// 客户端身份签名内容。
    /// </summary>
    public static byte[] SessionPayload(Guid cuid, ReadOnlySpan<byte> nonce) =>
        Payload($"classisland-v3-session:{cuid:D}:", nonce);

    /// <summary>
    /// 插件包签名内容。
    /// </summary>
    public static byte[] PluginPayload(string pluginId, string version, ReadOnlySpan<byte> sha256) =>
        Payload($"classisland-v3-plugin:{pluginId}:{version}:", sha256);

    /// <summary>
    /// 计算公钥 ID：公钥 DER 的 SHA-256 十六进制小写前 16 位。
    /// </summary>
    public static string KeyId(ReadOnlySpan<byte> publicKey) =>
        Convert.ToHexStringLower(SHA256.HashData(publicKey))[..16];

    /// <summary>
    /// 导入 P-256 公钥（SubjectPublicKeyInfo DER）。不是有效的 P-256 公钥时返回 null。
    /// </summary>
    public static ECDsa? ImportPublicKey(ReadOnlySpan<byte> publicKey)
    {
        if (publicKey.IsEmpty || publicKey.Length > 512)
        {
            return null;
        }

        var key = ECDsa.Create();
        try
        {
            key.ImportSubjectPublicKeyInfo(publicKey, out var read);
            if (read != publicKey.Length || key.KeySize != 256 ||
                key.ExportParameters(false).Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value)
            {
                key.Dispose();
                return null;
            }

            return key;
        }
        catch (CryptographicException)
        {
            key.Dispose();
            return null;
        }
    }

    /// <summary>
    /// 用公钥验证签名。
    /// </summary>
    public static bool Verify(ReadOnlySpan<byte> publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
    {
        if (signature.Length != SignatureLength)
        {
            return false;
        }

        using var key = ImportPublicKey(publicKey);
        return key != null && key.VerifyData(data, signature, HashAlgorithmName.SHA256);
    }

    private static byte[] Payload(string prefix, ReadOnlySpan<byte> data)
    {
        var prefixBytes = Encoding.UTF8.GetBytes(prefix);
        var result = new byte[prefixBytes.Length + data.Length];
        prefixBytes.CopyTo(result, 0);
        data.CopyTo(result.AsSpan(prefixBytes.Length));
        return result;
    }
}
