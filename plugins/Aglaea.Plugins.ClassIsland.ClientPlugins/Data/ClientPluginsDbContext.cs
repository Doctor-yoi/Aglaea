using Aglaea.PluginSdk.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Aglaea.Plugins.ClassIsland.ClientPlugins.Data;

/// <summary>
/// 客户端插件管理插件的数据库上下文。
/// </summary>
public sealed class ClientPluginsDbContext(DbContextOptions<ClientPluginsDbContext> options)
    : PluginDbContext(options)
{
    /// <summary>
    /// 分配。
    /// </summary>
    public DbSet<ClientPluginAssignment> Assignments => Set<ClientPluginAssignment>();

    /// <summary>
    /// 安装记录。
    /// </summary>
    public DbSet<ClientPluginInstallation> Installations => Set<ClientPluginInstallation>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<ClientPluginAssignment>(b =>
        {
            b.ToTable("Assignments");
            b.Property(a => a.PluginId).HasMaxLength(ClientPluginAssignment.MaxPluginIdLength);
            b.Property(a => a.TargetType).HasConversion<string>().HasMaxLength(16);
            b.HasIndex(a => new { a.PluginId, a.TargetType, a.TargetId }).IsUnique();
            b.HasIndex(a => a.TargetId);
        });
        modelBuilder.Entity<ClientPluginInstallation>(b =>
        {
            b.ToTable("Installations");
            b.HasKey(i => new { i.ClientId, i.PluginId });
            b.Property(i => i.PluginId).HasMaxLength(ClientPluginAssignment.MaxPluginIdLength);
            b.Property(i => i.Version).HasMaxLength(64);
            b.Property(i => i.State).HasConversion<string>().HasMaxLength(32);
            b.Property(i => i.RequestId).HasMaxLength(64);
            b.Property(i => i.Message).HasMaxLength(ClientPluginInstallation.MaxMessageLength);
            b.HasIndex(i => i.PluginId);
        });
    }
}

/// <summary>
/// 设计时（<c>dotnet ef migrations add</c>）使用的工厂。
/// </summary>
public sealed class ClientPluginsDbContextFactory : IDesignTimeDbContextFactory<ClientPluginsDbContext>
{
    /// <inheritdoc />
    public ClientPluginsDbContext CreateDbContext(string[] args) =>
        new(PluginDatabase.CreateDesignTimeOptions<ClientPluginsDbContext>(ClassIslandClientPluginsPlugin.PluginId));
}
