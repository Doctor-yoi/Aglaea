using System.Security.Cryptography;
using Aglaea.PluginSdk.Data;
using Microsoft.Extensions.DependencyInjection;

namespace Aglaea.Plugins.ClassIsland.V3.Security;

/// <summary>
/// 服务器的 v3 密钥（ECDSA P-256）。客户端注册时保存公钥，用于验证服务器身份与插件签名。首次使用时生成并保存在插件存储中。
/// </summary>
public sealed class V3ServerKey(IServiceProvider services) : IDisposable
{
    private const string StoreKey = "server-key";
    private readonly SemaphoreSlim _lock = new(1, 1);
    private ECDsa? _key;
    private byte[]? _publicKey;

    /// <summary>
    /// 公钥（SubjectPublicKeyInfo DER）。
    /// </summary>
    public byte[] PublicKey => _publicKey ?? throw new InvalidOperationException("服务器密钥尚未加载。");

    /// <summary>
    /// 公钥 ID。
    /// </summary>
    public string KeyId { get; private set; } = "";

    /// <summary>
    /// 加载密钥，首次使用时生成并保存。
    /// </summary>
    public async Task EnsureLoadedAsync(CancellationToken cancellationToken = default)
    {
        if (_key != null)
        {
            return;
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (_key != null)
            {
                return;
            }

            await using var scope = services.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<IPluginStore<ClassIslandV3Plugin>>();
            var stored = await store.GetAsync<StoredServerKey>(StoreKey, cancellationToken);
            var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            if (stored == null)
            {
                stored = new StoredServerKey(Convert.ToBase64String(key.ExportPkcs8PrivateKey()));
                await store.SetAsync(StoreKey, stored, cancellationToken);
            }
            else
            {
                key.ImportPkcs8PrivateKey(Convert.FromBase64String(stored.PrivateKey), out _);
            }

            _publicKey = key.ExportSubjectPublicKeyInfo();
            KeyId = V3Crypto.KeyId(_publicKey);
            _key = key;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>
    /// 签名。必须先调用 <see cref="EnsureLoadedAsync"/>。
    /// </summary>
    public byte[] Sign(byte[] data) =>
        (_key ?? throw new InvalidOperationException("服务器密钥尚未加载。")).SignData(data, HashAlgorithmName.SHA256);

    /// <inheritdoc />
    public void Dispose()
    {
        _key?.Dispose();
        _lock.Dispose();
    }

    private sealed record StoredServerKey(string PrivateKey);
}

/// <summary>
/// 客户端的 v3 公钥，按 CUID 保存在插件存储中。
/// </summary>
public sealed class V3ClientKeys(IPluginStore<ClassIslandV3Plugin> store, TimeProvider time)
{
    private static string Key(Guid cuid) => $"client-key:{cuid:D}";

    /// <summary>
    /// 获取客户端公钥。没有时返回 null。
    /// </summary>
    public async Task<byte[]?> GetAsync(Guid cuid, CancellationToken cancellationToken = default) =>
        await store.GetAsync<StoredClientKey>(Key(cuid), cancellationToken) is { } stored
            ? Convert.FromBase64String(stored.PublicKey)
            : null;

    /// <summary>
    /// 保存客户端公钥。
    /// </summary>
    public Task SetAsync(Guid cuid, byte[] publicKey, CancellationToken cancellationToken = default) =>
        store.SetAsync(Key(cuid), new StoredClientKey(Convert.ToBase64String(publicKey), time.GetUtcNow()),
            cancellationToken);

    /// <summary>
    /// 删除客户端公钥，客户端下次注册时可以绑定新的密钥。
    /// </summary>
    public Task<bool> DeleteAsync(Guid cuid, CancellationToken cancellationToken = default) =>
        store.DeleteAsync(Key(cuid), cancellationToken);

    private sealed record StoredClientKey(string PublicKey, DateTimeOffset RegisteredAt);
}
