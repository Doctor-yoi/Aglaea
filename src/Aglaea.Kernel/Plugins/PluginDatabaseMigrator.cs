using Aglaea.PluginSdk.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aglaea.Kernel.Plugins;

/// <summary>
/// 在服务器启动时迁移插件数据库。
/// </summary>
public static class PluginDatabaseMigrator
{
    /// <summary>
    /// 按加载顺序把已加载插件注册的数据库上下文迁移到最新版本。迁移失败的插件，以及必需依赖它的插件，标记为加载失败。
    /// </summary>
    /// <remarks>必须在内核数据库迁移之后、映射插件端点之前调用。</remarks>
    public static async Task MigrateAsync(IServiceProvider services, ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var host = services.GetRequiredService<PluginHost>();
        var registrations = services.GetServices<PluginDbContextRegistration>().ToList();
        var schemaOwners = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var plugin in host.LoadedPlugins.ToList())
        {
            var pluginId = plugin.Manifest.Id;
            var contexts = registrations.Where(r => r.PluginId == pluginId).Select(r => r.ContextType).Distinct()
                .ToList();
            if (contexts.Count == 0 || plugin.Status != PluginStatus.Loaded)
            {
                continue;
            }

            var schema = PluginDatabase.GetSchemaName(pluginId);
            if (schemaOwners.TryGetValue(schema, out var owner))
            {
                host.FailWithDependents(plugin, $"数据库 schema {schema} 已被插件 {owner} 使用。");
                continue;
            }

            schemaOwners[schema] = pluginId;
            try
            {
                foreach (var contextType in contexts)
                {
                    await MigrateContextAsync(services, logger, pluginId, schema, contextType, cancellationToken);
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "迁移插件 {PluginId} 的数据库时发生错误。", pluginId);
                host.FailWithDependents(plugin, $"数据库迁移失败：{ex.Message}");
            }
        }
    }

    private static async Task MigrateContextAsync(IServiceProvider services, ILogger logger, string pluginId,
        string schema, Type contextType, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = (DbContext)scope.ServiceProvider.GetRequiredService(contextType);
        if (db.Model.GetDefaultSchema() != schema)
        {
            throw new InvalidOperationException(
                $"{contextType.Name} 的默认 schema 不是 {schema}，重写 OnModelCreating 时必须调用基类实现。");
        }

        var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
        if (pending.Count == 0)
        {
            return;
        }

        logger.LogInformation("正在应用插件 {PluginId} 的数据库迁移（{Context}）：{Migrations}", pluginId,
            contextType.Name, string.Join(", ", pending));
        await db.Database.MigrateAsync(cancellationToken);
    }
}
