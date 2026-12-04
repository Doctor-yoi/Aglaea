using Aglaea.Plugins.ClassIsland.Core.Configs;
using Aglaea.PluginSdk.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Aglaea.Plugins.ClassIsland.Core.Data;

/// <summary>
/// ClassIsland 集控核心插件的数据库上下文。
/// </summary>
public sealed class ClassIslandCoreDbContext(DbContextOptions<ClassIslandCoreDbContext> options)
    : PluginDbContext(options)
{
    /// <summary>
    /// 配置对象。
    /// </summary>
    public DbSet<ConfigObject> ConfigObjects => Set<ConfigObject>();

    /// <summary>
    /// 配置分配。
    /// </summary>
    public DbSet<ConfigAssignment> ConfigAssignments => Set<ConfigAssignment>();

    /// <summary>
    /// 清单数据源的哈希版本。
    /// </summary>
    public DbSet<ManifestState> ManifestStates => Set<ManifestState>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<ConfigObject>(b =>
        {
            b.ToTable("ConfigObjects");
            b.Property(o => o.Kind).HasConversion<string>().HasMaxLength(32);
            b.Property(o => o.Name).HasMaxLength(ConfigObject.MaxNameLength);
            b.Property(o => o.Content).HasColumnType("jsonb");
            b.HasIndex(o => new { o.Kind, o.Key });
        });
        modelBuilder.Entity<ConfigAssignment>(b =>
        {
            b.ToTable("ConfigAssignments");
            b.Property(a => a.TargetType).HasConversion<string>().HasMaxLength(16);
            b.HasIndex(a => new { a.ObjectId, a.TargetType, a.TargetId }).IsUnique();
            b.HasIndex(a => new { a.TargetType, a.TargetId });
            b.HasOne<ConfigObject>().WithMany().HasForeignKey(a => a.ObjectId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<ManifestState>(b =>
        {
            b.ToTable("ManifestStates");
            b.HasKey(s => new { s.ClientId, s.Source });
            b.Property(s => s.Source).HasMaxLength(32);
            b.Property(s => s.Hash).HasMaxLength(64);
        });
    }
}

/// <summary>
/// 设计时（<c>dotnet ef migrations add</c>）使用的工厂。
/// </summary>
public sealed class ClassIslandCoreDbContextFactory : IDesignTimeDbContextFactory<ClassIslandCoreDbContext>
{
    /// <inheritdoc />
    public ClassIslandCoreDbContext CreateDbContext(string[] args) =>
        new(PluginDatabase.CreateDesignTimeOptions<ClassIslandCoreDbContext>(ClassIslandCorePlugin.PluginId));
}
