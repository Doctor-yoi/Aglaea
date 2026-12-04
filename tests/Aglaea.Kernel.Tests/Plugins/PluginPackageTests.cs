using Aglaea.Testing;
using Aglaea.Kernel.Plugins;

namespace Aglaea.Kernel.Tests.Plugins;

public class PluginPackageTests
{
    [Fact]
    public void OpensValidServerPlugin()
    {
        using var stream = new TestPackageBuilder()
            .WithManifest(TestPackageBuilder.ServerManifest(extra: """
                web:
                  entry: web/index.js
                clientPackage:
                  path: client/test.cipx
                  minClientVersion: 2.2.0.0
                permissions:
                  - id: test.read
                    name: 查看
                capabilities:
                  - screenshot
                dependencies:
                  - id: aglaea.other
                    isRequired: false
                """))
            .WithEntry("Aglaea.Test.dll")
            .WithEntry("web/index.js")
            .WithEntry("client/test.cipx")
            .Build();

        using var package = PluginPackage.Open(stream);

        var m = package.Manifest;
        Assert.True(m.IsServerPlugin);
        Assert.Equal("aglaea.test", m.Id);
        Assert.Equal("web/index.js", m.Web!.Entry);
        Assert.Equal("2.2.0.0", m.ClientPackage!.MinClientVersion);
        Assert.Equal("test.read", Assert.Single(m.Permissions).Id);
        Assert.Equal(["screenshot"], m.Capabilities);
        Assert.False(Assert.Single(m.Dependencies).IsRequired);
    }

    [Fact]
    public void OpensClassIslandClientPluginWithoutHost()
    {
        // 与 ClassIsland 插件模板生成的清单一致，未知字段应被忽略。
        using var stream = new TestPackageBuilder()
            .WithManifest("""
                id: classisland.example
                name: 示例
                description: 客户端插件
                entranceAssembly: Example.dll
                url: https://example.com
                version: 1.0.0.0
                apiVersion: 2.0.0.0
                author: someone
                supportedOSPlatforms: [windows]
                """)
            .Build();

        using var package = PluginPackage.Open(stream);

        Assert.False(package.Manifest.IsServerPlugin);
    }

    [Theory]
    [InlineData("Bad.Id")]
    [InlineData("-leading")]
    [InlineData("中文")]
    public void RejectsInvalidPluginId(string id)
    {
        using var stream = new TestPackageBuilder()
            .WithManifest(TestPackageBuilder.ServerManifest(id))
            .WithEntry("Aglaea.Test.dll")
            .Build();

        Assert.Throws<PluginPackageException>(() => PluginPackage.Open(stream));
    }

    [Fact]
    public void RejectsMissingManifest()
    {
        using var stream = new TestPackageBuilder().WithEntry("a.dll").Build();

        var ex = Assert.Throws<PluginPackageException>(() => PluginPackage.Open(stream));
        Assert.Contains("manifest.yml", ex.Message);
    }

    [Fact]
    public void RejectsNonZip()
    {
        using var stream = new MemoryStream("not a zip"u8.ToArray());

        Assert.Throws<PluginPackageException>(() => PluginPackage.Open(stream));
    }

    [Fact]
    public void RejectsMissingEntranceAssembly()
    {
        using var stream = new TestPackageBuilder()
            .WithManifest(TestPackageBuilder.ServerManifest())
            .Build();

        var ex = Assert.Throws<PluginPackageException>(() => PluginPackage.Open(stream));
        Assert.Contains("入口程序集", ex.Message);
    }

    [Fact]
    public void RejectsMissingEmbeddedClientPackage()
    {
        using var stream = new TestPackageBuilder()
            .WithManifest(TestPackageBuilder.ServerManifest(extra: """
                clientPackage:
                  path: client/missing.cipx
                """))
            .WithEntry("Aglaea.Test.dll")
            .Build();

        Assert.Throws<PluginPackageException>(() => PluginPackage.Open(stream));
    }

    [Theory]
    [InlineData("2.0.0")]
    [InlineData("1.9.0")]
    [InlineData("0.9.0")]
    public void RejectsIncompatibleApiVersion(string apiVersion)
    {
        using var stream = new TestPackageBuilder()
            .WithManifest(TestPackageBuilder.ServerManifest(apiVersion: apiVersion))
            .WithEntry("Aglaea.Test.dll")
            .Build();

        var ex = Assert.Throws<PluginPackageException>(() => PluginPackage.Open(stream));
        Assert.Contains("API 版本", ex.Message);
    }

    [Fact]
    public void ExtractRejectsPathTraversal()
    {
        using var stream = new TestPackageBuilder()
            .WithManifest(TestPackageBuilder.ServerManifest())
            .WithEntry("Aglaea.Test.dll")
            .WithEntry("../evil.txt", "x")
            .Build();
        using var package = PluginPackage.Open(stream);
        var target = Path.Combine(Path.GetTempPath(), "aglaea-test-" + Guid.NewGuid());

        try
        {
            Assert.Throws<PluginPackageException>(() => package.ExtractTo(target));
            Assert.False(File.Exists(Path.Combine(target, "..", "evil.txt")));
        }
        finally
        {
            if (Directory.Exists(target))
            {
                Directory.Delete(target, true);
            }
        }
    }

    [Fact]
    public void ExtractsFiles()
    {
        using var stream = new TestPackageBuilder()
            .WithManifest(TestPackageBuilder.ServerManifest())
            .WithEntry("Aglaea.Test.dll", "dll")
            .WithEntry("web/index.js", "js")
            .Build();
        using var package = PluginPackage.Open(stream);
        var target = Path.Combine(Path.GetTempPath(), "aglaea-test-" + Guid.NewGuid());

        try
        {
            package.ExtractTo(target);
            Assert.Equal("js", File.ReadAllText(Path.Combine(target, "web", "index.js")));
            Assert.True(File.Exists(Path.Combine(target, "manifest.yml")));
        }
        finally
        {
            Directory.Delete(target, true);
        }
    }
}
