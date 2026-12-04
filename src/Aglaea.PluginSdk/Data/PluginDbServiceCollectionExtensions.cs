using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace Aglaea.PluginSdk.Data;

/// <summary>
/// 注册插件数据库上下文。
/// </summary>
public static class PluginDbServiceCollectionExtensions
{
    /// <summary>
    /// 注册插件数据库上下文（作用域生存期）。服务器启动时会在处理请求之前把它迁移到最新版本，迁移失败时插件加载失败。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="context">插件上下文。</param>
    /// <param name="configureNpgsql">额外的 Npgsql 配置。</param>
    /// <param name="configure">额外的 EF Core 配置。</param>
    public static IServiceCollection AddPluginDbContext<TContext>(this IServiceCollection services,
        IPluginContext context, Action<NpgsqlDbContextOptionsBuilder>? configureNpgsql = null,
        Action<DbContextOptionsBuilder>? configure = null) where TContext : PluginDbContext
    {
        ArgumentNullException.ThrowIfNull(context);
        var pluginId = context.Manifest.Id;
        services.AddDbContext<TContext>((sp, options) =>
        {
            var connection = sp.GetRequiredService<IPluginDatabaseConnection>();
            PluginDatabase.Configure(options, pluginId, typeof(TContext), connection.ConnectionString,
                configureNpgsql);
            configure?.Invoke(options);
        });
        services.AddSingleton(new PluginDbContextRegistration(pluginId, typeof(TContext)));
        return services;
    }
}

/// <summary>
/// 插件数据库上下文的登记，供宿主在启动时执行迁移。
/// </summary>
internal sealed record PluginDbContextRegistration(string PluginId, Type ContextType);

/// <summary>
/// 提供插件数据库的连接字符串，由宿主实现。
/// </summary>
internal interface IPluginDatabaseConnection
{
    string ConnectionString { get; }
}
