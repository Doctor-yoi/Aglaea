using Aglaea.PluginSdk.Data;
using Microsoft.Extensions.DependencyInjection;
using Org.BouncyCastle.Bcpg.OpenPgp;
using PgpCore;

namespace Aglaea.Plugins.ClassIsland.V2.Security;

/// <summary>
/// 服务器的 OpenPGP 密钥。客户端注册时保存公钥，握手时用公钥加密挑战令牌，由服务器解密以证明身份。
/// </summary>
public sealed class V2ServerKey(IServiceProvider services)
{
    private const string StoreKey = "server-key";
    private readonly SemaphoreSlim _lock = new(1, 1);
    private Keys? _keys;

    /// <summary>
    /// 获取密钥，首次使用时生成并保存。
    /// </summary>
    public async Task<Keys> GetAsync(CancellationToken cancellationToken = default)
    {
        if (_keys != null)
        {
            return _keys;
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (_keys != null)
            {
                return _keys;
            }

            await using var scope = services.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<IPluginStore<ClassIslandV2Plugin>>();
            var stored = await store.GetAsync<StoredKey>(StoreKey, cancellationToken);
            if (stored == null)
            {
                stored = await GenerateAsync();
                await store.SetAsync(StoreKey, stored, cancellationToken);
            }

            return _keys = new Keys(stored.PublicKey, stored.PrivateKey);
        }
        finally
        {
            _lock.Release();
        }
    }

    private static async Task<StoredKey> GenerateAsync()
    {
        using var pgp = new PGP();
        using var publicKey = new MemoryStream();
        using var privateKey = new MemoryStream();
        await pgp.GenerateKeyAsync(publicKey, privateKey, "Aglaea", "", strength: 3072);
        return new StoredKey(
            System.Text.Encoding.UTF8.GetString(publicKey.ToArray()),
            System.Text.Encoding.UTF8.GetString(privateKey.ToArray()));
    }

    /// <summary>
    /// 已加载的密钥。
    /// </summary>
    public sealed class Keys
    {
        internal Keys(string publicKeyArmored, string privateKeyArmored)
        {
            PublicKeyArmored = publicKeyArmored;
            EncryptionKeys = new EncryptionKeys(publicKeyArmored, privateKeyArmored, "");
            using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(publicKeyArmored));
            using var decoder = PgpUtilities.GetDecoderStream(stream);
            KeyId = new PgpPublicKeyRing(decoder).GetPublicKey().KeyId;
        }

        /// <summary>
        /// ASCII 封装的公钥，注册时发给客户端。
        /// </summary>
        public string PublicKeyArmored { get; }

        /// <summary>
        /// 公钥 ID。客户端握手时带上它保存的公钥 ID。
        /// </summary>
        public long KeyId { get; }

        internal EncryptionKeys EncryptionKeys { get; }

        /// <summary>
        /// 解密客户端用公钥加密的消息。
        /// </summary>
        public async Task<string> DecryptAsync(string armoredMessage)
        {
            using var pgp = new PGP(EncryptionKeys);
            return await pgp.DecryptAsync(armoredMessage);
        }
    }

    private sealed record StoredKey(string PublicKey, string PrivateKey);
}
