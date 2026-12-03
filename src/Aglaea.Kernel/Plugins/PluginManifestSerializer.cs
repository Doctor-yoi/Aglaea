using Aglaea.PluginSdk.Plugins;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Aglaea.Kernel.Plugins;

/// <summary>
/// 读写插件清单 <c>manifest.yml</c>。命名约定与 ClassIsland 客户端保持一致（camelCase，忽略未知字段）。
/// </summary>
public static class PluginManifestSerializer
{
    /// <summary>
    /// 插件清单文件名。
    /// </summary>
    public const string ManifestFileName = "manifest.yml";

    private static readonly IDeserializer Deserializer = new DeserializerBuilder()
        .IgnoreUnmatchedProperties()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .Build();

    private static readonly ISerializer Serializer = new SerializerBuilder()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull)
        .Build();

    /// <summary>
    /// 从 YAML 文本解析插件清单。
    /// </summary>
    /// <exception cref="PluginPackageException">清单为空或格式错误。</exception>
    public static PluginManifest Deserialize(string yaml)
    {
        try
        {
            return Deserializer.Deserialize<PluginManifest?>(yaml)
                   ?? throw new PluginPackageException("插件清单为空。");
        }
        catch (YamlDotNet.Core.YamlException ex)
        {
            throw new PluginPackageException($"插件清单格式错误：{ex.Message}", ex);
        }
    }

    /// <summary>
    /// 将插件清单序列化为 YAML 文本。
    /// </summary>
    public static string Serialize(PluginManifest manifest) => Serializer.Serialize(manifest);
}
