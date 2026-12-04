using Aglaea.Kernel.Access;
using Aglaea.Kernel.Plugins;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Auditing;
using Aglaea.PluginSdk.Plugins;
using Aglaea.Server.Hosting;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Aglaea.Server.Plugins;

/// <summary>
/// 服务端插件管理端点。
/// </summary>
/// <remarks>
/// 安装插件等同于在服务器上执行任意代码，管理操作需要管理插件的全局权限。所有变更都在服务器重启后生效。
/// </remarks>
public static class PluginEndpoints
{
    /// <summary>
    /// 插件包的最大大小。
    /// </summary>
    public const long MaxPackageSize = 64 * 1024 * 1024;

    public static void MapPluginManagementEndpoints(this IEndpointRouteBuilder api)
    {
        var plugins = api.MapGroup("/plugins").WithTags("Plugins");
        plugins.MapGet("/", ListAsync).WithName("ListPlugins")
            .WithSummary("获取插件列表").WithDescription("包括已停用、加载失败和等待安装的插件。");
        plugins.MapPost("/", UploadAsync).WithName("UploadPlugin")
            .WithSummary("上传插件")
            .WithDescription("上传 .cipx 服务端插件包（表单字段 package），重启后安装。已有同 ID 的插件时重启后更新。")
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(MaxPackageSize));
        plugins.MapPost("/{id}/enable", EnableAsync).WithName("EnablePlugin").WithSummary("启用插件");
        plugins.MapPost("/{id}/disable", DisableAsync).WithName("DisablePlugin").WithSummary("停用插件");
        plugins.MapDelete("/{id}", UninstallAsync).WithName("UninstallPlugin")
            .WithSummary("卸载插件")
            .WithDescription("卸载已安装的插件，或取消尚未安装的上传包。内置插件不能卸载，只能停用。");
        plugins.MapGet("/web-entries", GetWebEntries).WithName("ListPluginWebEntries")
            .WithSummary("获取插件前端入口").WithDescription("返回已加载插件的前端入口，供 Web 外壳动态加载插件页面。任何已登录用户都可以调用。");
    }

    private static async Task<Ok<PluginListDto>> ListAsync(PluginHost host, AccessControl access,
        CancellationToken cancellationToken)
    {
        await access.EnsureGlobalPermissionAsync(KernelPermissions.PluginsManage, cancellationToken);
        return TypedResults.Ok(BuildList(host));
    }

    private static async Task<Accepted<PluginDto>> UploadAsync(IFormFile package, PluginHost host,
        AccessControl access, IOperationLogScope operationLog, CancellationToken cancellationToken)
    {
        await access.EnsureGlobalPermissionAsync(KernelPermissions.PluginsManage, cancellationToken);
        if (package.Length is 0 or > MaxPackageSize)
        {
            throw new DomainException(DomainErrorKind.Invalid, "plugin_package_invalid",
                $"插件包为空或超过 {MaxPackageSize / 1024 / 1024} MB。");
        }

        PluginManifest manifest;
        await using (var stream = package.OpenReadStream())
        {
            try
            {
                manifest = host.StageInstall(stream);
            }
            catch (PluginPackageException e)
            {
                throw new DomainException(DomainErrorKind.Invalid, "plugin_package_invalid", e.Message);
            }
        }

        operationLog.TargetType = "plugins";
        operationLog.TargetId = manifest.Id;
        operationLog.Summary = $"上传插件 {manifest.Id} {manifest.Version}";
        var dto = BuildList(host).Items.Single(p => p.Id == manifest.Id);
        return TypedResults.Accepted($"/api/v1/plugins/{manifest.Id}", dto);
    }

    private static Task<Ok<PluginListDto>> EnableAsync(string id, PluginHost host, AccessControl access,
        CancellationToken cancellationToken) =>
        SetEnabledAsync(id, true, host, access, cancellationToken);

    private static Task<Ok<PluginListDto>> DisableAsync(string id, PluginHost host, AccessControl access,
        CancellationToken cancellationToken) =>
        SetEnabledAsync(id, false, host, access, cancellationToken);

    private static async Task<Ok<PluginListDto>> SetEnabledAsync(string id, bool enabled, PluginHost host,
        AccessControl access, CancellationToken cancellationToken)
    {
        await access.EnsureGlobalPermissionAsync(KernelPermissions.PluginsManage, cancellationToken);
        try
        {
            host.SetEnabled(id, enabled);
        }
        catch (KeyNotFoundException)
        {
            throw NotFound();
        }

        return TypedResults.Ok(BuildList(host));
    }

    private static async Task<Ok<PluginListDto>> UninstallAsync(string id, PluginHost host, AccessControl access,
        CancellationToken cancellationToken)
    {
        await access.EnsureGlobalPermissionAsync(KernelPermissions.PluginsManage, cancellationToken);
        try
        {
            host.Uninstall(id);
        }
        catch (KeyNotFoundException)
        {
            throw NotFound();
        }
        catch (InvalidOperationException e)
        {
            throw new DomainException(DomainErrorKind.Conflict, "plugin_builtin_uninstall", e.Message);
        }

        return TypedResults.Ok(BuildList(host));
    }

    private static Ok<List<PluginWebEntryDto>> GetWebEntries(PluginHost host) =>
        TypedResults.Ok(host.LoadedPlugins
            .Where(p => !string.IsNullOrWhiteSpace(p.Manifest.Web?.Entry))
            .Select(p => new PluginWebEntryDto(p.Manifest.Id, p.Manifest.Name, p.Manifest.Version,
                $"{PluginHostingExtensions.PluginWebRequestPath}/{p.Manifest.Id}/{Path.GetFileName(p.Manifest.Web!.Entry)}"))
            .ToList());

    private static PluginListDto BuildList(PluginHost host)
    {
        var pending = host.GetPendingChanges();
        var installs = pending.Installs.ToDictionary(m => m.Id, StringComparer.Ordinal);
        var all = host.Plugins.Select(p => p.Manifest)
            .Concat(pending.Installs.Where(m => host.Plugins.All(p => p.Manifest.Id != m.Id)))
            .ToList();

        var items = new List<PluginDto>();
        foreach (var plugin in host.Plugins)
        {
            var id = plugin.Manifest.Id;
            var enabled = !pending.Disabled.Contains(id);
            var action = pending.Uninstalls.Contains(id) ? PluginPendingAction.Uninstall
                : installs.ContainsKey(id) ? PluginPendingAction.Update
                : plugin.Status == PluginStatus.Disabled && enabled ? PluginPendingAction.Enable
                : plugin.Status != PluginStatus.Disabled && !enabled ? PluginPendingAction.Disable
                : PluginPendingAction.None;
            items.Add(ToDto(plugin.Manifest, plugin.IsBuiltin, plugin.Status, plugin.Error, enabled, action,
                installs.GetValueOrDefault(id)?.Version, all));
        }

        foreach (var manifest in pending.Installs.Where(m => host.Plugins.All(p => p.Manifest.Id != m.Id)))
        {
            items.Add(ToDto(manifest, false, null, null, !pending.Disabled.Contains(manifest.Id),
                PluginPendingAction.Install, manifest.Version, all));
        }

        return new PluginListDto(items, items.Any(i => i.PendingAction != PluginPendingAction.None));
    }

    private static PluginDto ToDto(PluginManifest manifest, bool isBuiltin, PluginStatus? status, string? error,
        bool enabled, PluginPendingAction action, string? pendingVersion, IReadOnlyList<PluginManifest> all) =>
        new(manifest.Id,
            manifest.Name,
            manifest.Description,
            manifest.Version,
            manifest.Author,
            manifest.ApiVersion,
            manifest.Url,
            isBuiltin,
            status,
            error,
            enabled,
            action,
            pendingVersion,
            !string.IsNullOrWhiteSpace(manifest.Web?.Entry),
            manifest.ClientPackage?.Path,
            manifest.ClientPackage?.MinClientVersion,
            manifest.Dependencies.Select(d => new PluginDependencyDto(d.Id, d.IsRequired)).ToList(),
            all.Where(m => m.Dependencies.Any(d => d.IsRequired && d.Id == manifest.Id)).Select(m => m.Id)
                .Distinct().Order(StringComparer.Ordinal).ToList(),
            manifest.Permissions.Select(p => new PluginPermissionDto(p.Id, p.Name, p.Description)).ToList(),
            manifest.Capabilities);

    private static DomainException NotFound() =>
        new(DomainErrorKind.NotFound, "plugin_not_found", "插件不存在。");
}
