using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace Aglaea.PluginSdk.Data;

/// <summary>
/// 插件数据库的命名与配置。
/// </summary>
/// <remarks>
/// 所有插件与内核共用同一个 PostgreSQL 数据库，每个插件使用独立的 schema，迁移历史表也保存在该 schema 中。
/// </remarks>
public static class PluginDatabase
{
    /// <summary>
    /// 迁移历史表的名称。
    /// </summary>
    public const string MigrationsHistoryTable = "__EFMigrationsHistory";

    /// <summary>
    /// <see cref="IPluginStore{TPlugin}"/> 中键的最大长度。
    /// </summary>
    public const int MaxStoreKeyLength = 256;

    private const string SchemaPrefix = "plugin_";

    // PostgreSQL 标识符最长 63 字节。
    private const int MaxSchemaLength = 63;

    /// <summary>
    /// 获取插件的 schema 名称：<c>plugin_</c> 加上把 <c>.</c> 与 <c>-</c> 替换为 <c>_</c> 的插件 ID。
    /// 超过 63 个字符时截断，并附加插件 ID 的哈希。
    /// </summary>
    public static string GetSchemaName(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        var schema = SchemaPrefix + pluginId.ToLowerInvariant().Replace('.', '_').Replace('-', '_');
        if (schema.Length <= MaxSchemaLength)
        {
            return schema;
        }

        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(pluginId)))[..8];
        return schema[..(MaxSchemaLength - hash.Length - 1)] + "_" + hash;
    }

    /// <summary>
    /// 将数据库上下文配置为使用插件的 schema。
    /// </summary>
    /// <param name="options">选项生成器。</param>
    /// <param name="pluginId">插件 ID。</param>
    /// <param name="contextType">数据库上下文类型，迁移从其所在的程序集中查找。</param>
    /// <param name="connectionString">数据库连接字符串。</param>
    /// <param name="configureNpgsql">额外的 Npgsql 配置。</param>
    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, string pluginId, Type contextType,
        string connectionString, Action<NpgsqlDbContextOptionsBuilder>? configureNpgsql = null)
    {
        var schema = GetSchemaName(pluginId);
        options.UseNpgsql(connectionString, npgsql =>
        {
            npgsql.MigrationsHistoryTable(MigrationsHistoryTable, schema);
            // 插件程序集位于独立的加载上下文中，不能按名称查找，必须直接指定程序集。
            npgsql.MigrationsAssembly(contextType.Assembly);
            configureNpgsql?.Invoke(npgsql);
        });
        ((IDbContextOptionsBuilderInfrastructure)options).AddOrUpdateExtension(new PluginDbOptionsExtension(pluginId,
            schema));
        return options;
    }

    /// <summary>
    /// 创建设计时（<c>dotnet ef migrations add</c>）使用的选项。在插件的 <c>IDesignTimeDbContextFactory</c> 中调用。
    /// </summary>
    /// <param name="pluginId">插件 ID，必须与清单中的 ID 一致，否则生成的迁移使用错误的 schema。</param>
    /// <param name="connectionString">数据库连接字符串。生成迁移不需要连接数据库。</param>
    public static DbContextOptions<TContext> CreateDesignTimeOptions<TContext>(string pluginId,
        string connectionString = "Host=localhost;Database=aglaea") where TContext : PluginDbContext
    {
        var options = new DbContextOptionsBuilder<TContext>();
        Configure(options, pluginId, typeof(TContext), connectionString);
        return options.Options;
    }
}
