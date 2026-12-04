using System.Text.Json;
using Aglaea.PluginSdk.Clients;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Aglaea.Kernel.Clients;

/// <summary>
/// 将 <see cref="ClientInfo"/> 以 JSON 存入 <c>jsonb</c> 列。
/// </summary>
internal static class ClientInfoJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static ValueConverter<ClientInfo?, string> Converter { get; } = new(
        v => Serialize(v),
        v => JsonSerializer.Deserialize<ClientInfo>(v, Options));

    // ClientInfo 不可变，快照直接使用原对象；集合属性按值比较需要比较序列化结果。
    public static ValueComparer<ClientInfo?> Comparer { get; } = new(
        (a, b) => Serialize(a) == Serialize(b),
        v => Serialize(v).GetHashCode(),
        v => v);

    private static string Serialize(ClientInfo? value) => JsonSerializer.Serialize(value, Options);
}
