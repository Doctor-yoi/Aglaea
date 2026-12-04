using Aglaea.Testing;
using System.Runtime.Loader;
using Aglaea.Kernel.Access;
using Aglaea.Kernel.Plugins;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Plugins;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aglaea.Kernel.Tests.Plugins;

public sealed class PluginHostTests : IDisposable
{
    private const string SampleId = "aglaea.test.sample";
    private const string DependentId = "aglaea.test.dependent";
    private const string SampleAssembly = "Aglaea.TestPlugins.Sample.dll";
    private const string DependentAssembly = "Aglaea.TestPlugins.Dependent.dll";

    private static readonly string TestPluginsPath = Path.Combine(AppContext.BaseDirectory, "test-plugins");

    private readonly string _root = Path.Combine(Path.GetTempPath(), "aglaea-tests", Guid.NewGuid().ToString("N"));
    private readonly PluginHostOptions _options;

    public PluginHostTests()
    {
        _options = new PluginHostOptions
        {
            BuiltinPluginsPath = Path.Combine(_root, "builtin"),
            PluginsDataPath = Path.Combine(_root, "plugins"),
        };
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    [Fact]
    public void LoadsPluginsInDependencyOrderAndSharesTypes()
    {
        AddBuiltin(DependentId, DependentAssembly, dependencies: [SampleId]);
        AddBuiltin(SampleId, SampleAssembly);

        var host = Load(new Dictionary<string, string?> { [$"Plugins:{SampleId}:Greeting"] = "你好" });

        Assert.Equal([SampleId, DependentId], host.Plugins.Select(p => p.Manifest.Id));
        Assert.All(host.Plugins, p => Assert.Equal(PluginStatus.Loaded, p.Status));

        var sample = host.Plugins[0];
        var dependent = host.Plugins[1];
        Assert.IsAssignableFrom<AglaeaPlugin>(sample.Instance);
        Assert.Equal(SampleId, sample.Instance!.Context.Manifest.Id);
        Assert.True(sample.Instance.Context.IsBuiltin);
        Assert.True(Directory.Exists(sample.Instance.Context.DataDirectory));

        var sampleContext = AssemblyLoadContext.GetLoadContext(sample.Instance.GetType().Assembly);
        var dependentContext = AssemblyLoadContext.GetLoadContext(dependent.Instance!.GetType().Assembly);
        Assert.IsType<PluginLoadContext>(sampleContext);
        Assert.IsType<PluginLoadContext>(dependentContext);
        Assert.NotSame(sampleContext, dependentContext);
        // SDK 程序集始终来自宿主。
        Assert.Same(AssemblyLoadContext.Default,
            AssemblyLoadContext.GetLoadContext(typeof(AglaeaPlugin).Assembly));

        var services = new ServiceCollection();
        host.InitializePlugins(services);
        using var provider = services.BuildServiceProvider();

        // 依赖插件使用的 IGreeter 必须与示例插件注册的是同一个类型，才能从容器中解析出来。
        var serviceType = dependent.Instance.GetType().Assembly
            .GetType("Aglaea.TestPlugins.Dependent.DependentService", throwOnError: true)!;
        var service = provider.GetRequiredService(serviceType);
        var result = serviceType.GetMethod("Run")!.Invoke(service, null);
        Assert.Equal("你好, dependent", result);

        Assert.Same(host, provider.GetRequiredService<PluginHost>());
        Assert.Equal([SampleId, DependentId], provider.GetServices<PermissionSource>().Select(s => s.SourceId));
        Assert.Same(sample.Instance, provider.GetRequiredService(sample.Instance.GetType()));
    }

    [Fact]
    public void DisabledPluginIsNotLoadedAndRequiredDependentsFail()
    {
        AddBuiltin(SampleId, SampleAssembly);
        AddBuiltin(DependentId, DependentAssembly, dependencies: [SampleId]);
        Load().SetEnabled(SampleId, false);

        var host = Load();

        Assert.True(host.IsDisabled(SampleId));
        Assert.Equal(PluginStatus.Disabled, Get(host, SampleId).Status);
        var dependent = Get(host, DependentId);
        Assert.Equal(PluginStatus.Failed, dependent.Status);
        Assert.Contains(SampleId, dependent.Error);
        Assert.Empty(host.LoadedPlugins);

        host.SetEnabled(SampleId, true);
        Assert.Equal(2, Load().LoadedPlugins.Count());
    }

    [Fact]
    public void PluginWithoutEntranceAssemblyFailsWithoutAffectingOthers()
    {
        AddBuiltin(SampleId, SampleAssembly);
        AddBuiltin("aglaea.test.broken", "Missing.dll", copyAssembly: false);

        var host = Load();

        Assert.Equal(PluginStatus.Loaded, Get(host, SampleId).Status);
        var broken = Get(host, "aglaea.test.broken");
        Assert.Equal(PluginStatus.Failed, broken.Status);
        Assert.Contains("Missing.dll", broken.Error);
    }

    [Fact]
    public void PluginThatThrowsDuringInitializeIsMarkedFailed()
    {
        AddBuiltin(SampleId, SampleAssembly);
        var host = Load(new Dictionary<string, string?> { [$"Plugins:{SampleId}:ThrowOnInitialize"] = "true" });

        host.InitializePlugins(new ServiceCollection());

        var sample = Get(host, SampleId);
        Assert.Equal(PluginStatus.Failed, sample.Status);
        Assert.Null(sample.Instance);
        Assert.Contains("初始化失败", sample.Error);
    }

    [Fact]
    public void IgnoresClientPluginsInPluginDirectories()
    {
        var directory = Path.Combine(_options.BuiltinPluginsPath, "client");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, PluginManifestSerializer.ManifestFileName), """
            id: some.client.plugin
            name: 客户端插件
            version: 1.0.0
            entranceAssembly: Client.dll
            """);

        Assert.Empty(Load().Plugins);
    }

    [Fact]
    public void StagedPackageIsInstalledOnNextLoadAndOverridesBuiltin()
    {
        AddBuiltin(SampleId, SampleAssembly, version: "1.0.0");
        var host = Load();

        using var package = BuildPackage(SampleId, SampleAssembly, version: "2.0.0");
        var manifest = host.StageInstall(package);

        Assert.Equal("2.0.0", manifest.Version);
        Assert.True(host.IsRestartRequired);
        Assert.Equal("1.0.0", Get(host, SampleId).Manifest.Version);

        var reloaded = Load();
        var sample = Get(reloaded, SampleId);
        Assert.Equal(PluginStatus.Loaded, sample.Status);
        Assert.Equal("2.0.0", sample.Manifest.Version);
        Assert.False(sample.IsBuiltin);
        Assert.StartsWith(Path.GetFullPath(_options.PluginsDataPath), sample.Directory);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(_options.PluginsDataPath, "pending")));
    }

    [Fact]
    public void UninstallingInstalledPluginRestoresBuiltinVersion()
    {
        AddBuiltin(SampleId, SampleAssembly, version: "1.0.0");
        using var package = BuildPackage(SampleId, SampleAssembly, version: "2.0.0");
        Load().StageInstall(package);
        var installed = Load();
        Assert.False(Get(installed, SampleId).IsBuiltin);

        installed.Uninstall(SampleId);
        var reloaded = Load();

        var sample = Get(reloaded, SampleId);
        Assert.True(sample.IsBuiltin);
        Assert.Equal("1.0.0", sample.Manifest.Version);
        Assert.Throws<InvalidOperationException>(() => reloaded.Uninstall(SampleId));
    }

    [Fact]
    public void UninstallingStagedPackageCancelsInstallation()
    {
        using var first = BuildPackage(SampleId, SampleAssembly);
        Load().StageInstall(first);
        var host = Load();

        using var second = BuildPackage(SampleId, SampleAssembly, version: "2.0.0");
        host.StageInstall(second);
        host.Uninstall(SampleId);

        Assert.Empty(Load().Plugins);
    }

    [Fact]
    public void UninstallingCancelsPendingInstallOfNewPlugin()
    {
        var host = Load();
        using var package = BuildPackage(SampleId, SampleAssembly);
        host.StageInstall(package);
        Assert.Equal([SampleId], host.GetPendingChanges().Installs.Select(m => m.Id));

        host.Uninstall(SampleId);

        Assert.Empty(host.GetPendingChanges().Installs);
        Assert.Empty(Load().Plugins);
        Assert.Throws<KeyNotFoundException>(() => host.Uninstall(SampleId));
    }

    [Fact]
    public void UninstallingBuiltinPluginCancelsPendingUpdateOnly()
    {
        AddBuiltin(SampleId, SampleAssembly, version: "1.0.0");
        var host = Load();
        using var package = BuildPackage(SampleId, SampleAssembly, version: "2.0.0");
        host.StageInstall(package);

        host.Uninstall(SampleId);

        Assert.Empty(host.GetPendingChanges().Installs);
        Assert.Empty(host.GetPendingChanges().Uninstalls);
        var reloaded = Load();
        Assert.Equal("1.0.0", Get(reloaded, SampleId).Manifest.Version);
        Assert.Throws<InvalidOperationException>(() => reloaded.Uninstall(SampleId));
    }

    [Fact]
    public void ReportsPendingChanges()
    {
        AddBuiltin(SampleId, SampleAssembly);
        using (var dependent = BuildPackage(DependentId, DependentAssembly))
        {
            Load().StageInstall(dependent);
        }

        var host = Load();
        using var update = BuildPackage(DependentId, DependentAssembly, version: "2.0.0");
        host.StageInstall(update);
        host.SetEnabled(SampleId, false);

        var pending = host.GetPendingChanges();
        Assert.Equal("2.0.0", Assert.Single(pending.Installs).Version);
        Assert.Equal([SampleId], pending.Disabled);
        Assert.Empty(pending.Uninstalls);

        host.Uninstall(DependentId);
        pending = host.GetPendingChanges();
        Assert.Empty(pending.Installs);
        Assert.Equal([DependentId], pending.Uninstalls);
    }

    [Fact]
    public void RejectsClientPluginPackage()
    {
        using var package = new TestPackageBuilder()
            .WithManifest("""
                id: some.client.plugin
                name: 客户端插件
                version: 1.0.0
                entranceAssembly: Client.dll
                """)
            .Build();

        Assert.Throws<PluginPackageException>(() => Load().StageInstall(package));
    }

    [Fact]
    public void ManagingUnknownPluginThrows()
    {
        var host = Load();

        Assert.Throws<KeyNotFoundException>(() => host.SetEnabled("aglaea.unknown", false));
        Assert.Throws<KeyNotFoundException>(() => host.Uninstall("aglaea.unknown"));
    }

    private PluginHost Load(Dictionary<string, string?>? configuration = null) =>
        PluginHost.Load(
            _options,
            new ConfigurationBuilder().AddInMemoryCollection(configuration ?? []).Build(),
            new HostingEnvironment { EnvironmentName = "Testing", ContentRootPath = _root },
            NullLogger.Instance);

    private static LoadedPlugin Get(PluginHost host, string id) => host.Plugins.Single(p => p.Manifest.Id == id);

    private void AddBuiltin(string id, string assembly, string version = "1.0.0", string[]? dependencies = null,
        bool copyAssembly = true)
    {
        var directory = Path.Combine(_options.BuiltinPluginsPath, id);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, PluginManifestSerializer.ManifestFileName),
            Manifest(id, assembly, version, dependencies));
        if (copyAssembly)
        {
            File.Copy(Path.Combine(TestPluginsPath, assembly), Path.Combine(directory, assembly));
        }
    }

    private static MemoryStream BuildPackage(string id, string assembly, string version = "1.0.0") =>
        new TestPackageBuilder()
            .WithManifest(Manifest(id, assembly, version, null))
            .WithEntry(assembly, File.ReadAllBytes(Path.Combine(TestPluginsPath, assembly)))
            .Build();

    private static string Manifest(string id, string assembly, string version, string[]? dependencies)
    {
        var dependencyYaml = dependencies is { Length: > 0 }
            ? "dependencies:\n" + string.Join("\n", dependencies.Select(d => $"  - id: {d}"))
            : "";
        return $"""
            id: {id}
            name: {id}
            version: {version}
            apiVersion: {SdkInfo.ApiVersion}
            entranceAssembly: {assembly}
            host: {PluginManifest.AglaeaHost}
            {dependencyYaml}
            """;
    }
}
