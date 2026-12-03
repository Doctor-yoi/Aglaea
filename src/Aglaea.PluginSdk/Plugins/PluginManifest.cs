namespace Aglaea.PluginSdk.Plugins;

/// <summary>
/// 插件清单，对应插件包根目录下的 <c>manifest.yml</c>。
/// </summary>
/// <remarks>
/// 公共字段与 ClassIsland 客户端插件清单保持一致，Aglaea 额外识别 <see cref="Host"/>、<see cref="Web"/>、
/// <see cref="ClientPackage"/>、<see cref="Permissions"/> 与 <see cref="Capabilities"/>。
/// ClassIsland 解析清单时会忽略未知字段，因此这些扩展字段不会影响客户端。
/// </remarks>
public sealed class PluginManifest
{
    /// <summary>
    /// 服务端插件的 <see cref="Host"/> 取值。
    /// </summary>
    public const string AglaeaHost = "aglaea";

    /// <summary>
    /// 插件 ID。
    /// </summary>
    public string Id { get; set; } = "";

    /// <summary>
    /// 插件名称。
    /// </summary>
    public string Name { get; set; } = "";

    /// <summary>
    /// 插件描述。
    /// </summary>
    public string Description { get; set; } = "";

    /// <summary>
    /// 插件图标在插件包中的相对路径。
    /// </summary>
    public string Icon { get; set; } = "icon.png";

    /// <summary>
    /// 插件自述文件在插件包中的相对路径。
    /// </summary>
    public string Readme { get; set; } = "README.md";

    /// <summary>
    /// 插件主页。
    /// </summary>
    public string? Url { get; set; }

    /// <summary>
    /// 插件版本。
    /// </summary>
    public string Version { get; set; } = "";

    /// <summary>
    /// 插件使用的 API 版本。对服务端插件而言是 Aglaea PluginSdk 的版本。
    /// </summary>
    public string ApiVersion { get; set; } = "";

    /// <summary>
    /// 插件作者。
    /// </summary>
    public string Author { get; set; } = "";

    /// <summary>
    /// 入口程序集在插件包中的相对路径。
    /// </summary>
    public string EntranceAssembly { get; set; } = "";

    /// <summary>
    /// 插件依赖。
    /// </summary>
    public List<PluginDependency> Dependencies { get; set; } = [];

    /// <summary>
    /// 插件宿主。为 <see cref="AglaeaHost"/> 时表示这是 Aglaea 服务端插件，缺省时表示 ClassIsland 客户端插件。
    /// </summary>
    public string? Host { get; set; }

    /// <summary>
    /// 插件的 Web 前端信息。
    /// </summary>
    public PluginWebManifest? Web { get; set; }

    /// <summary>
    /// 内嵌的客户端插件信息。
    /// </summary>
    public ClientPackageManifest? ClientPackage { get; set; }

    /// <summary>
    /// 插件注册的权限点。
    /// </summary>
    public List<PluginPermissionDefinition> Permissions { get; set; } = [];

    /// <summary>
    /// 插件功能所依赖的客户端能力。
    /// </summary>
    public List<string> Capabilities { get; set; } = [];

    /// <summary>
    /// 是否为 Aglaea 服务端插件。
    /// </summary>
    public bool IsServerPlugin => string.Equals(Host, AglaeaHost, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// 插件依赖信息。
/// </summary>
public sealed class PluginDependency
{
    /// <summary>
    /// 依赖的插件 ID。
    /// </summary>
    public string Id { get; set; } = "";

    /// <summary>
    /// 是否为必选依赖。必选依赖缺失或无法加载时，插件也无法加载。
    /// </summary>
    public bool IsRequired { get; set; } = true;
}

/// <summary>
/// 插件的 Web 前端信息。
/// </summary>
public sealed class PluginWebManifest
{
    /// <summary>
    /// 前端 ESM 入口在插件包中的相对路径。
    /// </summary>
    public string Entry { get; set; } = "";
}

/// <summary>
/// 内嵌的客户端插件信息。
/// </summary>
public sealed class ClientPackageManifest
{
    /// <summary>
    /// 客户端插件包（.cipx）在服务端插件包中的相对路径。
    /// </summary>
    public string Path { get; set; } = "";

    /// <summary>
    /// 客户端插件要求的最低 ClassIsland 版本。
    /// </summary>
    public string? MinClientVersion { get; set; }
}

/// <summary>
/// 插件注册的权限点定义。
/// </summary>
public sealed class PluginPermissionDefinition
{
    /// <summary>
    /// 权限点 ID，建议以插件 ID 或其简称为前缀，例如 <c>profiles.classplan.write</c>。
    /// </summary>
    public string Id { get; set; } = "";

    /// <summary>
    /// 权限点名称。
    /// </summary>
    public string Name { get; set; } = "";

    /// <summary>
    /// 权限点描述。
    /// </summary>
    public string Description { get; set; } = "";
}
