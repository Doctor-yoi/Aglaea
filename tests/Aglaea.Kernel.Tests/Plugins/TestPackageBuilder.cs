using System.IO.Compression;
using System.Text;

namespace Aglaea.Kernel.Tests.Plugins;

/// <summary>
/// 在内存中构造测试用的插件包。
/// </summary>
internal sealed class TestPackageBuilder
{
    private readonly Dictionary<string, byte[]> _entries = new();

    public TestPackageBuilder WithEntry(string path, string content = "") =>
        WithEntry(path, Encoding.UTF8.GetBytes(content));

    public TestPackageBuilder WithEntry(string path, byte[] content)
    {
        _entries[path] = content;
        return this;
    }

    public TestPackageBuilder WithManifest(string yaml) => WithEntry("manifest.yml", yaml);

    public MemoryStream Build()
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, content) in _entries)
            {
                using var entry = archive.CreateEntry(path).Open();
                entry.Write(content);
            }
        }

        stream.Position = 0;
        return stream;
    }

    public static string ServerManifest(string id = "aglaea.test", string apiVersion = "1.0.0", string extra = "") => $"""
        id: {id}
        name: 测试插件
        version: 1.2.3
        apiVersion: {apiVersion}
        author: tester
        entranceAssembly: Aglaea.Test.dll
        host: aglaea
        {extra}
        """;
}
