using System.IO.Compression;
using System.Text.RegularExpressions;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Plugins;

namespace Aglaea.Kernel.Plugins;

/// <summary>
/// 已打开的插件包（.cipx）。插件包是一个 zip 压缩包，根目录下包含 <c>manifest.yml</c>。
/// </summary>
public sealed partial class PluginPackage : IDisposable
{
    private readonly ZipArchive _archive;

    private PluginPackage(ZipArchive archive, PluginManifest manifest)
    {
        _archive = archive;
        Manifest = manifest;
    }

    /// <summary>
    /// 插件清单。
    /// </summary>
    public PluginManifest Manifest { get; }

    /// <summary>
    /// 打开并校验插件包。
    /// </summary>
    /// <param name="stream">插件包数据流。调用方负责保持其可读直到本对象释放。</param>
    /// <exception cref="PluginPackageException">插件包无效。</exception>
    public static PluginPackage Open(Stream stream)
    {
        ZipArchive archive;
        try
        {
            archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException ex)
        {
            throw new PluginPackageException("插件包不是有效的 zip 压缩包。", ex);
        }

        try
        {
            var manifestEntry = archive.GetEntry(PluginManifestSerializer.ManifestFileName)
                                ?? throw new PluginPackageException(
                                    $"插件包根目录下缺少 {PluginManifestSerializer.ManifestFileName}。");
            using var reader = new StreamReader(manifestEntry.Open());
            var manifest = PluginManifestSerializer.Deserialize(reader.ReadToEnd());
            var package = new PluginPackage(archive, manifest);
            package.Validate();
            return package;
        }
        catch
        {
            archive.Dispose();
            throw;
        }
    }

    /// <summary>
    /// 校验插件 ID 是否合法：只能包含小写字母、数字、点、下划线和连字符，且以字母或数字开头。
    /// </summary>
    public static bool IsValidPluginId(string id) => PluginIdRegex().IsMatch(id);

    /// <summary>
    /// 判断插件包中是否存在指定条目。
    /// </summary>
    public bool ContainsEntry(string path) => _archive.GetEntry(NormalizeEntryPath(path)) != null;

    /// <summary>
    /// 打开插件包中的指定条目。
    /// </summary>
    /// <exception cref="FileNotFoundException">条目不存在。</exception>
    public Stream OpenEntry(string path) =>
        (_archive.GetEntry(NormalizeEntryPath(path)) ?? throw new FileNotFoundException("插件包中不存在此条目。", path))
        .Open();

    /// <summary>
    /// 将插件包解压到指定目录。目录必须不存在或为空。
    /// </summary>
    /// <exception cref="PluginPackageException">插件包中有指向目标目录之外的条目。</exception>
    public void ExtractTo(string directory)
    {
        var root = Path.GetFullPath(directory);
        var rootWithSeparator = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(root);
        foreach (var entry in _archive.Entries)
        {
            var target = Path.GetFullPath(Path.Combine(root, entry.FullName));
            if (!target.StartsWith(rootWithSeparator, StringComparison.Ordinal))
            {
                throw new PluginPackageException($"插件包条目 {entry.FullName} 指向插件目录之外。");
            }

            if (entry.FullName.EndsWith('/'))
            {
                Directory.CreateDirectory(target);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: false);
        }
    }

    /// <inheritdoc />
    public void Dispose() => _archive.Dispose();

    private void Validate()
    {
        var m = Manifest;
        if (!IsValidPluginId(m.Id))
        {
            throw new PluginPackageException($"插件 ID “{m.Id}”无效。插件 ID 只能包含小写字母、数字、点、下划线和连字符。");
        }

        if (string.IsNullOrWhiteSpace(m.Name))
        {
            throw new PluginPackageException("插件名称不能为空。");
        }

        if (!Version.TryParse(m.Version, out _))
        {
            throw new PluginPackageException($"插件版本“{m.Version}”无效。");
        }

        foreach (var dependency in m.Dependencies)
        {
            if (!IsValidPluginId(dependency.Id))
            {
                throw new PluginPackageException($"依赖的插件 ID “{dependency.Id}”无效。");
            }
        }

        if (!m.IsServerPlugin)
        {
            // 客户端插件只作为可下发的包存储，其余字段由 ClassIsland 客户端负责校验。
            return;
        }

        if (!Version.TryParse(m.ApiVersion, out var apiVersion))
        {
            throw new PluginPackageException($"插件 API 版本“{m.ApiVersion}”无效。");
        }

        if (apiVersion.Major != SdkInfo.ApiVersion.Major || apiVersion > SdkInfo.ApiVersion)
        {
            throw new PluginPackageException(
                $"插件需要的 API 版本 {apiVersion} 与当前 Aglaea 的 API 版本 {SdkInfo.ApiVersion} 不兼容。");
        }

        if (string.IsNullOrWhiteSpace(m.EntranceAssembly) || !ContainsEntry(m.EntranceAssembly))
        {
            throw new PluginPackageException($"插件包中找不到入口程序集“{m.EntranceAssembly}”。");
        }

        if (m.Web is { } web && (string.IsNullOrWhiteSpace(web.Entry) || !ContainsEntry(web.Entry)))
        {
            throw new PluginPackageException($"插件包中找不到前端入口“{web.Entry}”。");
        }

        if (m.ClientPackage is { } clientPackage)
        {
            if (string.IsNullOrWhiteSpace(clientPackage.Path) || !ContainsEntry(clientPackage.Path))
            {
                throw new PluginPackageException($"插件包中找不到内嵌的客户端插件“{clientPackage.Path}”。");
            }

            if (clientPackage.MinClientVersion != null && !Version.TryParse(clientPackage.MinClientVersion, out _))
            {
                throw new PluginPackageException($"客户端最低版本“{clientPackage.MinClientVersion}”无效。");
            }
        }

        var duplicatedPermission = m.Permissions.GroupBy(x => x.Id).FirstOrDefault(x => x.Count() > 1);
        if (duplicatedPermission != null)
        {
            throw new PluginPackageException($"权限点“{duplicatedPermission.Key}”重复定义。");
        }
    }

    private static string NormalizeEntryPath(string path) => path.Replace('\\', '/').TrimStart('/', '.');

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]*$")]
    private static partial Regex PluginIdRegex();
}
