using Microsoft.EntityFrameworkCore;

namespace Aglaea.PluginSdk.Data;

/// <summary>
/// 插件数据库上下文的基类。插件的表位于独立的 schema 中（见 <see cref="PluginDatabase.GetSchemaName"/>），
/// 迁移在服务器启动时自动执行。
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>使用 <see cref="PluginDbServiceCollectionExtensions.AddPluginDbContext{TContext}"/> 注册。</item>
/// <item>重写 <see cref="OnModelCreating"/> 时必须调用基类实现。</item>
/// <item>迁移与上下文放在同一个程序集中，用 <c>dotnet ef migrations add</c> 生成，
/// 设计时工厂使用 <see cref="PluginDatabase.CreateDesignTimeOptions{TContext}"/>。</item>
/// <item>不要访问其它 schema 中的表；内核与其它插件的表结构不是公开接口。</item>
/// </list>
/// </remarks>
public abstract class PluginDbContext : DbContext
{
    /// <summary>
    /// 初始化插件数据库上下文。
    /// </summary>
    /// <param name="options">由 <see cref="PluginDatabase.Configure"/> 配置的选项。</param>
    protected PluginDbContext(DbContextOptions options) : base(options)
    {
        var extension = options.FindExtension<PluginDbOptionsExtension>()
                        ?? throw new InvalidOperationException(
                            $"{GetType().Name} 未配置插件 schema，请使用 AddPluginDbContext 注册。");
        PluginId = extension.PluginId;
        Schema = extension.Schema;
    }

    /// <summary>
    /// 所属插件的 ID。
    /// </summary>
    public string PluginId { get; }

    /// <summary>
    /// 插件的 schema。
    /// </summary>
    public string Schema { get; }

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
    }
}
