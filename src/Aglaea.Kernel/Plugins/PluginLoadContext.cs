using System.Reflection;
using System.Runtime.Loader;

namespace Aglaea.Kernel.Plugins;

/// <summary>
/// 为每个插件提供隔离的 <see cref="AssemblyLoadContext"/>。
/// </summary>
/// <remarks>
/// 宿主自带的程序集（共享框架、Aglaea.PluginSdk、Aglaea.Kernel 及其依赖）始终使用宿主中的实例，
/// 以保证插件与宿主之间传递的类型一致；其次从依赖插件的加载上下文中查找；最后从插件自身目录加载。
/// </remarks>
public sealed class PluginLoadContext : AssemblyLoadContext
{
    private static readonly Lazy<HashSet<string>> HostAssemblyNames = new(LoadHostAssemblyNames);

    private readonly AssemblyDependencyResolver _resolver;
    private readonly IReadOnlyList<PluginLoadContext> _dependencies;

    public PluginLoadContext(string pluginId, string entranceAssemblyPath, IReadOnlyList<PluginLoadContext> dependencies)
        : base($"Aglaea.Plugin[{pluginId}]")
    {
        PluginId = pluginId;
        _resolver = new AssemblyDependencyResolver(entranceAssemblyPath);
        _dependencies = dependencies;
    }

    /// <summary>
    /// 插件 ID。
    /// </summary>
    public string PluginId { get; }

    /// <summary>
    /// 判断程序集是否由宿主提供。
    /// </summary>
    public static bool IsHostAssembly(AssemblyName name) =>
        name.Name != null && HostAssemblyNames.Value.Contains(name.Name);

    /// <inheritdoc />
    protected override Assembly? Load(AssemblyName assemblyName)
    {
        if (IsHostAssembly(assemblyName))
        {
            return null;
        }

        foreach (var dependency in _dependencies)
        {
            var assembly = dependency.LoadFromDependency(assemblyName);
            if (assembly != null)
            {
                return assembly;
            }
        }

        var path = _resolver.ResolveAssemblyToPath(assemblyName);
        return path != null ? LoadFromAssemblyPath(path) : null;
    }

    /// <inheritdoc />
    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        var path = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
        return path != null ? LoadUnmanagedDllFromPath(path) : IntPtr.Zero;
    }

    /// <summary>
    /// 供依赖本插件的插件查找程序集。只返回本插件已加载或能从本插件目录加载的程序集。
    /// </summary>
    private Assembly? LoadFromDependency(AssemblyName assemblyName)
    {
        var loaded = Assemblies.FirstOrDefault(a => AssemblyName.ReferenceMatchesDefinition(assemblyName, a.GetName()));
        if (loaded != null)
        {
            return loaded;
        }

        var path = _resolver.ResolveAssemblyToPath(assemblyName);
        return path != null ? LoadFromAssemblyPath(path) : null;
    }

    private static HashSet<string> LoadHostAssemblyNames()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string tpa)
        {
            foreach (var path in tpa.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                names.Add(Path.GetFileNameWithoutExtension(path));
            }
        }

        foreach (var assembly in Default.Assemblies)
        {
            if (assembly.GetName().Name is { } name)
            {
                names.Add(name);
            }
        }

        return names;
    }
}
