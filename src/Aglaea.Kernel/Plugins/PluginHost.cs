using System.Reflection;
using Aglaea.Kernel.Access;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Plugins;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aglaea.Kernel.Plugins;

/// <summary>
/// 插件宿主：发现、加载、初始化插件，并管理插件的安装、卸载与启停。
/// </summary>
/// <remarks>
/// 插件在服务容器构建之前加载。安装、卸载、启停操作只修改磁盘上的状态，在服务器重启后生效。
/// </remarks>
public sealed class PluginHost
{
    private readonly PluginHostOptions _options;
    private readonly PluginStateStore _stateStore;
    private ILogger _logger;
    private readonly List<LoadedPlugin> _plugins = [];
    // 安装、卸载、启停会读写磁盘上的状态文件与暂存目录，串行执行。
    private readonly Lock _mutationLock = new();

    private PluginHost(PluginHostOptions options, ILogger logger)
    {
        _options = options;
        _logger = logger;
        _stateStore = new PluginStateStore(options.StateFilePath);
    }

    /// <summary>
    /// 宿主发现的全部插件（包括已停用和加载失败的插件），按加载顺序排列，无法加载的插件排在最后。
    /// </summary>
    public IReadOnlyList<LoadedPlugin> Plugins => _plugins;

    /// <summary>
    /// 已成功加载的插件。
    /// </summary>
    public IEnumerable<LoadedPlugin> LoadedPlugins => _plugins.Where(x => x.Status == PluginStatus.Loaded);

    /// <summary>
    /// 是否有等待重启后生效的变更。
    /// </summary>
    public bool IsRestartRequired { get; private set; }

    /// <summary>
    /// 发现并加载插件。
    /// </summary>
    public static PluginHost Load(PluginHostOptions options, IConfiguration configuration,
        IHostEnvironment environment, ILogger logger)
    {
        var host = new PluginHost(options, logger);
        host.ApplyPendingOperations();
        host.DiscoverAndLoad(configuration, environment);
        return host;
    }

    /// <summary>
    /// 替换宿主使用的日志记录器。插件在宿主日志系统可用之前加载，宿主构建完成后应调用此方法切换到宿主的日志系统。
    /// </summary>
    public void UseLogger(ILogger logger) => _logger = logger;

    /// <summary>
    /// 调用所有已加载插件的 <see cref="AglaeaPlugin.Initialize"/>。
    /// </summary>
    public void InitializePlugins(IServiceCollection services)
    {
        services.AddSingleton(this);
        services.AddSingleton<IPluginCatalog>(new PluginCatalog(this));
        foreach (var plugin in LoadedPlugins.ToList())
        {
            try
            {
                var manifest = plugin.Manifest;
                plugin.Instance!.Initialize(plugin.Instance.Context, services);
                services.AddSingleton(plugin.Instance.GetType(), plugin.Instance);
                services.AddSingleton(new PermissionSource(manifest.Id, manifest.Permissions
                    .Select(p => new PermissionInfo(p.Id, p.Name, p.Description, false, manifest.Id))
                    .ToList()));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "初始化插件 {PluginId} 时发生错误。", plugin.Manifest.Id);
                plugin.Fail($"初始化失败：{ex.Message}");
            }
        }
    }

    /// <summary>
    /// 将插件标记为加载失败，并将必需依赖它的已加载插件一并标记为加载失败。
    /// </summary>
    internal void FailWithDependents(LoadedPlugin plugin, string error)
    {
        plugin.Fail(error);
        foreach (var dependent in LoadedPlugins.Where(p =>
                         p.Manifest.Dependencies.Any(d => d.IsRequired && d.Id == plugin.Manifest.Id))
                     .ToList())
        {
            FailWithDependents(dependent, $"必需的依赖 {plugin.Manifest.Id} 加载失败。");
        }
    }

    /// <summary>
    /// 调用所有已加载插件的 <see cref="AglaeaPlugin.MapEndpoints"/>。
    /// </summary>
    public void MapPluginEndpoints(IEndpointRouteBuilder endpoints)
    {
        foreach (var plugin in LoadedPlugins.ToList())
        {
            try
            {
                // 在分组上标记插件 ID，供操作日志等识别端点来源。
                var group = endpoints.MapGroup("").WithMetadata(new PluginEndpointMetadata(plugin.Manifest.Id));
                plugin.Instance!.MapEndpoints(group);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "映射插件 {PluginId} 的端点时发生错误。", plugin.Manifest.Id);
                plugin.Fail($"映射端点失败：{ex.Message}");
            }
        }
    }

    /// <summary>
    /// 暂存一个服务端插件包，在重启后安装。已存在同 ID 的插件时，重启后将被替换。
    /// </summary>
    /// <returns>插件包的清单。</returns>
    /// <exception cref="PluginPackageException">插件包无效，或不是服务端插件。</exception>
    public PluginManifest StageInstall(Stream packageStream)
    {
        using var buffer = new MemoryStream();
        packageStream.CopyTo(buffer);
        buffer.Position = 0;

        PluginManifest manifest;
        using (var package = PluginPackage.Open(buffer))
        {
            manifest = package.Manifest;
        }

        if (!manifest.IsServerPlugin)
        {
            throw new PluginPackageException("这是一个客户端插件包，不能作为服务端插件安装。");
        }

        lock (_mutationLock)
        {
            Directory.CreateDirectory(_options.PendingPath);
            File.WriteAllBytes(PendingPackagePath(manifest.Id), buffer.ToArray());
            _stateStore.Update(s => s.PendingUninstall.Remove(manifest.Id));
            IsRestartRequired = true;
        }

        _logger.LogInformation("已暂存插件 {PluginId} {Version}，将在重启后安装。", manifest.Id, manifest.Version);
        return manifest;
    }

    /// <summary>
    /// 设置插件是否启用，在重启后生效。
    /// </summary>
    /// <exception cref="KeyNotFoundException">插件不存在。</exception>
    public void SetEnabled(string pluginId, bool enabled)
    {
        EnsureExists(pluginId);
        lock (_mutationLock)
        {
            _stateStore.Update(s =>
            {
                if (enabled)
                {
                    s.Disabled.Remove(pluginId);
                }
                else
                {
                    s.Disabled.Add(pluginId);
                }
            });
            IsRestartRequired = true;
        }
    }

    /// <summary>
    /// 卸载插件，在重启后生效。
    /// </summary>
    /// <remarks>
    /// 已上传但尚未安装的插件包会被取消安装。内置插件不能卸载，只能停用；但可以取消其待安装的更新包，
    /// 卸载覆盖了内置插件的已安装版本后，将恢复使用内置版本。
    /// </remarks>
    /// <exception cref="KeyNotFoundException">插件不存在。</exception>
    /// <exception cref="InvalidOperationException">插件是内置插件，且没有待安装的更新包。</exception>
    public void Uninstall(string pluginId)
    {
        lock (_mutationLock)
        {
            var plugin = _plugins.FirstOrDefault(x => x.Manifest.Id == pluginId);
            var pending = PendingPackagePath(pluginId);
            var hasPending = PluginPackage.IsValidPluginId(pluginId) && File.Exists(pending);
            if (plugin == null && !hasPending)
            {
                throw new KeyNotFoundException($"找不到插件 {pluginId}。");
            }

            if (plugin is { IsBuiltin: true } && !hasPending)
            {
                throw new InvalidOperationException("内置插件不能卸载，只能停用。");
            }

            if (hasPending)
            {
                File.Delete(pending);
            }

            if (plugin is { IsBuiltin: false })
            {
                _stateStore.Update(s => s.PendingUninstall.Add(pluginId));
            }

            IsRestartRequired = true;
        }
    }

    /// <summary>
    /// 获取等待重启后生效的变更。
    /// </summary>
    public PluginPendingChanges GetPendingChanges()
    {
        lock (_mutationLock)
        {
            var installs = new List<PluginManifest>();
            if (Directory.Exists(_options.PendingPath))
            {
                foreach (var file in Directory.EnumerateFiles(_options.PendingPath, "*.cipx").Order(StringComparer.Ordinal))
                {
                    try
                    {
                        using var stream = File.OpenRead(file);
                        using var package = PluginPackage.Open(stream);
                        installs.Add(package.Manifest);
                    }
                    catch (Exception ex) when (ex is PluginPackageException or IOException)
                    {
                        _logger.LogWarning(ex, "读取待安装的插件包 {File} 失败。", file);
                    }
                }
            }

            var state = _stateStore.Read();
            return new PluginPendingChanges(installs, state.PendingUninstall.ToHashSet(StringComparer.Ordinal),
                state.Disabled.ToHashSet(StringComparer.Ordinal));
        }
    }

    /// <summary>
    /// 查询插件是否被设置为停用。
    /// </summary>
    public bool IsDisabled(string pluginId) => _stateStore.Read().Disabled.Contains(pluginId);

    private string PendingPackagePath(string pluginId) => Path.Combine(_options.PendingPath, pluginId + ".cipx");

    private LoadedPlugin EnsureExists(string pluginId) =>
        _plugins.FirstOrDefault(x => x.Manifest.Id == pluginId)
        ?? throw new KeyNotFoundException($"找不到插件 {pluginId}。");

    private void ApplyPendingOperations()
    {
        var state = _stateStore.Read();
        foreach (var id in state.PendingUninstall)
        {
            var directory = Path.Combine(_options.InstalledPath, id);
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
                _logger.LogInformation("已卸载插件 {PluginId}。", id);
            }
        }

        if (state.PendingUninstall.Count > 0)
        {
            _stateStore.Update(s => s.PendingUninstall.Clear());
        }

        if (!Directory.Exists(_options.PendingPath))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(_options.PendingPath, "*.cipx"))
        {
            try
            {
                using var stream = File.OpenRead(file);
                using var package = PluginPackage.Open(stream);
                var target = Path.Combine(_options.InstalledPath, package.Manifest.Id);
                var staging = target + ".installing";
                if (Directory.Exists(staging))
                {
                    Directory.Delete(staging, true);
                }

                package.ExtractTo(staging);
                if (Directory.Exists(target))
                {
                    Directory.Delete(target, true);
                }

                Directory.Move(staging, target);
                _logger.LogInformation("已安装插件 {PluginId} {Version}。", package.Manifest.Id, package.Manifest.Version);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "安装插件包 {File} 失败。", file);
            }
            finally
            {
                File.Delete(file);
            }
        }
    }

    private void DiscoverAndLoad(IConfiguration configuration, IHostEnvironment environment)
    {
        var discovered = new Dictionary<string, LoadedPlugin>(StringComparer.Ordinal);
        // 先发现内置插件，再用已安装的插件覆盖同 ID 的内置插件（例如通过上传更新内置插件）。
        foreach (var plugin in Discover(_options.BuiltinPluginsPath, isBuiltin: true)
                     .Concat(Discover(_options.InstalledPath, isBuiltin: false)))
        {
            discovered[plugin.Manifest.Id] = plugin;
        }

        var state = _stateStore.Read();
        foreach (var plugin in discovered.Values.Where(p => state.Disabled.Contains(p.Manifest.Id)))
        {
            plugin.Status = PluginStatus.Disabled;
        }

        var candidates = discovered.Values.Where(p => p.Status == PluginStatus.Loaded).ToList();
        var order = PluginLoadOrderResolver.Resolve(candidates.Select(p => p.Manifest));
        foreach (var (id, reason) in order.Failures)
        {
            discovered[id].Fail(reason);
        }

        var contexts = new Dictionary<string, PluginLoadContext>(StringComparer.Ordinal);
        foreach (var id in order.LoadOrder)
        {
            var plugin = discovered[id];
            var failedDependency = plugin.Manifest.Dependencies
                .FirstOrDefault(d => d.IsRequired && !contexts.ContainsKey(d.Id));
            if (failedDependency != null)
            {
                plugin.Fail($"依赖的必选插件 {failedDependency.Id} 无法加载。");
                continue;
            }

            try
            {
                LoadPlugin(plugin, contexts, configuration, environment);
                contexts[id] = plugin.LoadContext!;
                _logger.LogInformation("已加载插件 {PluginId} {Version}。", id, plugin.Manifest.Version);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "加载插件 {PluginId} 失败。", id);
                plugin.Fail(ex.Message);
            }
        }

        var orderIndex = order.LoadOrder.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
        _plugins.AddRange(discovered.Values.OrderBy(p => orderIndex.GetValueOrDefault(p.Manifest.Id, int.MaxValue))
            .ThenBy(p => p.Manifest.Id, StringComparer.Ordinal));
    }

    private IEnumerable<LoadedPlugin> Discover(string root, bool isBuiltin)
    {
        if (!Directory.Exists(root))
        {
            yield break;
        }

        foreach (var directory in Directory.EnumerateDirectories(root).Order(StringComparer.Ordinal))
        {
            if (directory.EndsWith(".installing", StringComparison.Ordinal))
            {
                continue;
            }

            var manifestPath = Path.Combine(directory, PluginManifestSerializer.ManifestFileName);
            if (!File.Exists(manifestPath))
            {
                continue;
            }

            PluginManifest manifest;
            try
            {
                manifest = PluginManifestSerializer.Deserialize(File.ReadAllText(manifestPath));
            }
            catch (PluginPackageException ex)
            {
                _logger.LogError(ex, "无法读取插件清单 {Path}。", manifestPath);
                continue;
            }

            if (!manifest.IsServerPlugin)
            {
                _logger.LogWarning("目录 {Directory} 中的插件 {PluginId} 不是服务端插件，已忽略。", directory, manifest.Id);
                continue;
            }

            yield return new LoadedPlugin(manifest, Path.GetFullPath(directory), isBuiltin);
        }
    }

    private void LoadPlugin(LoadedPlugin plugin, IReadOnlyDictionary<string, PluginLoadContext> loadedContexts,
        IConfiguration configuration, IHostEnvironment environment)
    {
        var manifest = plugin.Manifest;
        var entrancePath = Path.GetFullPath(Path.Combine(plugin.Directory, manifest.EntranceAssembly));
        if (!File.Exists(entrancePath))
        {
            throw new FileNotFoundException($"找不到入口程序集 {manifest.EntranceAssembly}。", entrancePath);
        }

        var dependencies = manifest.Dependencies
            .Where(d => loadedContexts.ContainsKey(d.Id))
            .Select(d => loadedContexts[d.Id])
            .ToList();
        var context = new PluginLoadContext(manifest.Id, entrancePath, dependencies);
        var assembly = context.LoadFromAssemblyName(AssemblyName.GetAssemblyName(entrancePath));
        var entranceTypes = assembly.GetExportedTypes()
            .Where(t => t is { IsAbstract: false, IsClass: true } && typeof(AglaeaPlugin).IsAssignableFrom(t))
            .ToList();
        var entranceType = entranceTypes.Count switch
        {
            0 => throw new InvalidOperationException($"入口程序集中没有继承 {nameof(AglaeaPlugin)} 的公开类型。"),
            > 1 => throw new InvalidOperationException($"入口程序集中有多个继承 {nameof(AglaeaPlugin)} 的公开类型。"),
            _ => entranceTypes[0]
        };

        var instance = (AglaeaPlugin)(Activator.CreateInstance(entranceType)
                                      ?? throw new InvalidOperationException("无法创建插件入口实例。"));
        var dataDirectory = Path.Combine(_options.PluginDataRoot, manifest.Id);
        Directory.CreateDirectory(dataDirectory);
        instance.Context = new PluginContext(
            manifest,
            plugin.Directory,
            dataDirectory,
            configuration.GetSection($"Plugins:{manifest.Id}"),
            environment,
            plugin.IsBuiltin);

        plugin.LoadContext = context;
        plugin.Instance = instance;
        plugin.Status = PluginStatus.Loaded;
    }

    private sealed class PluginCatalog(PluginHost host) : IPluginCatalog
    {
        public IReadOnlyList<LoadedPluginInfo> GetLoadedPlugins() =>
            host.LoadedPlugins.Select(p => new LoadedPluginInfo(p.Manifest, p.Directory, p.IsBuiltin)).ToList();
    }
}
