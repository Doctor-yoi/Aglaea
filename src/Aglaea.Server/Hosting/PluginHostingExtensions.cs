using Aglaea.Kernel.Plugins;
using Microsoft.Extensions.FileProviders;

namespace Aglaea.Server.Hosting;

/// <summary>
/// 将插件宿主接入 ASP.NET 宿主。
/// </summary>
public static class PluginHostingExtensions
{
    /// <summary>
    /// 插件前端文件的请求路径前缀。
    /// </summary>
    public const string PluginWebRequestPath = "/plugins-web";

    /// <summary>
    /// 发现并加载插件，然后调用插件的 <c>Initialize</c> 注册服务。必须在构建宿主之前调用。
    /// </summary>
    /// <remarks>
    /// 内置插件目录为程序目录下的 <c>plugins/builtin</c>，插件数据目录为配置项 <c>Aglaea:DataPath</c>
    /// （缺省为内容根目录下的 <c>data</c>）下的 <c>plugins</c>。
    /// </remarks>
    public static PluginHost AddAglaeaPlugins(this IHostApplicationBuilder builder)
    {
        var dataPath = builder.Configuration["Aglaea:DataPath"];
        dataPath = string.IsNullOrWhiteSpace(dataPath)
            ? Path.Combine(builder.Environment.ContentRootPath, "data")
            : Path.GetFullPath(dataPath, builder.Environment.ContentRootPath);
        var options = new PluginHostOptions
        {
            // 内置插件目录默认位于程序目录下，可通过 Aglaea:Plugins:BuiltinPath 覆盖（主要用于测试）。
            BuiltinPluginsPath = builder.Configuration["Aglaea:Plugins:BuiltinPath"] is { Length: > 0 } builtinPath
                ? Path.GetFullPath(builtinPath, builder.Environment.ContentRootPath)
                : Path.Combine(AppContext.BaseDirectory, "plugins", "builtin"),
            PluginsDataPath = Path.Combine(dataPath, "plugins"),
        };

        // 插件在服务容器构建之前加载，此时还没有宿主的日志系统，因此临时创建一个日志工厂。
        using var loggerFactory = LoggerFactory.Create(logging => logging
            .AddConfiguration(builder.Configuration.GetSection("Logging"))
            .AddSimpleConsole());
        var host = PluginHost.Load(options, builder.Configuration, builder.Environment,
            loggerFactory.CreateLogger<PluginHost>());
        host.InitializePlugins(builder.Services);
        return host;
    }

    /// <summary>
    /// 迁移插件数据库。迁移失败的插件不会映射端点。
    /// </summary>
    /// <remarks>必须在内核数据库迁移之后、<see cref="MapAglaeaPlugins"/> 之前调用。</remarks>
    public static Task MigratePluginDatabasesAsync(this WebApplication app) =>
        PluginDatabaseMigrator.MigrateAsync(app.Services, app.Services.GetRequiredService<ILogger<PluginHost>>());

    /// <summary>
    /// 映射插件的端点与插件前端文件。
    /// </summary>
    public static void MapAglaeaPlugins(this WebApplication app)
    {
        var host = app.Services.GetRequiredService<PluginHost>();
        host.UseLogger(app.Services.GetRequiredService<ILogger<PluginHost>>());

        foreach (var plugin in host.LoadedPlugins.Where(p => p.Manifest.Web != null))
        {
            var entryDirectory = Path.GetDirectoryName(plugin.Manifest.Web!.Entry);
            var webRoot = Path.GetFullPath(Path.Combine(plugin.Directory, entryDirectory ?? ""));
            if (!Directory.Exists(webRoot))
            {
                continue;
            }

            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = new PhysicalFileProvider(webRoot),
                RequestPath = $"{PluginWebRequestPath}/{plugin.Manifest.Id}",
            });
        }

        // 插件端点默认要求登录。面向客户端的端点（如客户端绑定）由插件自行声明 AllowAnonymous 并实现自己的认证。
        host.MapPluginEndpoints(app.MapGroup("/").RequireAuthorization());
    }
}
