using System.IO.Compression;
using System.Security.Cryptography;
using Aglaea.Plugins.ClassIsland.Core.ClientPlugins;
using Aglaea.PluginSdk.Plugins;
using Microsoft.Extensions.Logging;

namespace Aglaea.Plugins.ClassIsland.ClientPlugins;

/// <summary>
/// 一个可下发的客户端插件包。
/// </summary>
/// <param name="Package">包信息。</param>
/// <param name="FilePath">包文件的完整路径。</param>
/// <param name="SourcePluginId">内嵌该包的服务端插件 ID。</param>
/// <param name="SourcePluginName">内嵌该包的服务端插件名称。</param>
/// <param name="Description">客户端插件的描述。</param>
public sealed record ClientPluginCatalogEntry(
    ClientPluginPackage Package,
    string FilePath,
    string SourcePluginId,
    string SourcePluginName,
    string? Description);

/// <summary>
/// 已加载的服务端插件内嵌的客户端插件包。插件变更在重启后生效，所以首次使用时扫描一次。
/// </summary>
/// <remarks>同一客户端插件被多个服务端插件内嵌时，取版本最高的一个。</remarks>
public sealed partial class ClientPluginCatalog(IPluginCatalog plugins, ILogger<ClientPluginCatalog> logger)
    : IClientPluginPackageSource
{
    private const long MaxManifestBytes = 64 * 1024;

    private readonly Lazy<IReadOnlyDictionary<string, ClientPluginCatalogEntry>> _entries =
        new(() => Scan(plugins, logger));

    /// <summary>
    /// 全部可下发的客户端插件包，按插件 ID 排序。
    /// </summary>
    public IReadOnlyList<ClientPluginCatalogEntry> List() =>
        _entries.Value.Values.OrderBy(e => e.Package.PluginId, StringComparer.Ordinal).ToList();

    /// <summary>
    /// 按客户端插件 ID 查找。
    /// </summary>
    public ClientPluginCatalogEntry? Get(string pluginId) => _entries.Value.GetValueOrDefault(pluginId);

    /// <inheritdoc />
    public ClientPluginPackage? Find(string pluginId, string version) =>
        Get(pluginId) is { } entry && entry.Package.Version == version ? entry.Package : null;

    /// <inheritdoc />
    public Stream? OpenRead(string pluginId, string version) =>
        Get(pluginId) is { } entry && entry.Package.Version == version && File.Exists(entry.FilePath)
            ? File.OpenRead(entry.FilePath)
            : null;

    private static Dictionary<string, ClientPluginCatalogEntry> Scan(IPluginCatalog plugins,
        ILogger<ClientPluginCatalog> logger)
    {
        var result = new Dictionary<string, ClientPluginCatalogEntry>(StringComparer.Ordinal);
        foreach (var plugin in plugins.GetLoadedPlugins())
        {
            if (plugin.Manifest.ClientPackage is not { Path: { Length: > 0 } relativePath } clientPackage)
            {
                continue;
            }

            try
            {
                var entry = Read(plugin, relativePath, clientPackage.MinClientVersion);
                if (result.TryGetValue(entry.Package.PluginId, out var existing))
                {
                    LogDuplicate(logger, entry.Package.PluginId, existing.SourcePluginId, plugin.Manifest.Id);
                    if (CompareVersions(entry.Package.Version, existing.Package.Version) <= 0)
                    {
                        continue;
                    }
                }

                result[entry.Package.PluginId] = entry;
            }
            catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                LogInvalidPackage(logger, e, plugin.Manifest.Id, relativePath);
            }
        }

        return result;
    }

    private static ClientPluginCatalogEntry Read(LoadedPluginInfo plugin, string relativePath,
        string? minClientVersion)
    {
        var root = Path.GetFullPath(plugin.Directory);
        var file = Path.GetFullPath(Path.Combine(root, relativePath));
        if (!file.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                StringComparison.Ordinal))
        {
            throw new InvalidDataException("客户端插件包路径不在插件目录内。");
        }

        byte[] sha256;
        long size;
        using (var stream = File.OpenRead(file))
        {
            size = stream.Length;
            sha256 = SHA256.HashData(stream);
        }

        Dictionary<string, string> manifest;
        using (var zip = ZipFile.OpenRead(file))
        {
            var manifestEntry = zip.GetEntry("manifest.yml") ??
                                throw new InvalidDataException("客户端插件包中没有 manifest.yml。");
            if (manifestEntry.Length > MaxManifestBytes)
            {
                throw new InvalidDataException("manifest.yml 过大。");
            }

            using var reader = new StreamReader(manifestEntry.Open());
            manifest = ParseTopLevel(reader.ReadToEnd());
        }

        if (!manifest.TryGetValue("id", out var id) || string.IsNullOrWhiteSpace(id) ||
            !manifest.TryGetValue("version", out var version) || string.IsNullOrWhiteSpace(version))
        {
            throw new InvalidDataException("客户端插件的 manifest.yml 缺少 id 或 version。");
        }

        var name = manifest.GetValueOrDefault("name") is { Length: > 0 } n ? n : id;
        return new ClientPluginCatalogEntry(
            new ClientPluginPackage(id, version, name, size, sha256, minClientVersion),
            file, plugin.Manifest.Id, plugin.Manifest.Name, manifest.GetValueOrDefault("description"));
    }

    /// <summary>
    /// 读取 YAML 顶层的标量字段。客户端插件清单的 id、name、version、description 都是单行标量。
    /// </summary>
    internal static Dictionary<string, string> ParseTopLevel(string yaml)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var rawLine in yaml.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            if (line.Length == 0 || char.IsWhiteSpace(line[0]) || line[0] is '#' or '-')
            {
                continue;
            }

            var colon = line.IndexOf(':');
            if (colon <= 0)
            {
                continue;
            }

            var key = line[..colon].Trim();
            var value = line[(colon + 1)..].Trim();
            if (value.Length >= 2 && (value[0] == '"' && value[^1] == '"' || value[0] == '\'' && value[^1] == '\''))
            {
                value = value[1..^1];
            }
            else if (value.IndexOf(" #", StringComparison.Ordinal) is var comment and >= 0)
            {
                value = value[..comment].TrimEnd();
            }

            result.TryAdd(key, value);
        }

        return result;
    }

    /// <summary>
    /// 比较两个版本号。都能解析为 <see cref="Version"/> 时按版本比较，否则按字符串比较。
    /// </summary>
    internal static int CompareVersions(string left, string right) =>
        Version.TryParse(left, out var l) && Version.TryParse(right, out var r)
            ? l.CompareTo(r)
            : string.CompareOrdinal(left, right);

    [LoggerMessage(LogLevel.Warning, "插件 {PluginId} 内嵌的客户端插件包 {Path} 无效，已忽略。")]
    private static partial void LogInvalidPackage(ILogger logger, Exception exception, string pluginId, string path);

    [LoggerMessage(LogLevel.Warning, "客户端插件 {ClientPluginId} 同时由 {First} 与 {Second} 内嵌，使用版本较高的一个。")]
    private static partial void LogDuplicate(ILogger logger, string clientPluginId, string first, string second);
}
