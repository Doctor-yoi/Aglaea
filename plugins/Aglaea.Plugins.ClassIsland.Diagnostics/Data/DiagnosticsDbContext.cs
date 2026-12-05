using Aglaea.PluginSdk.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Aglaea.Plugins.ClassIsland.Diagnostics.Data;

/// <summary>
/// 从客户端拉取的一份配置或日志。
/// </summary>
public sealed class DiagnosticSnapshot
{
    /// <summary>
    /// ID。
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// 客户端 ID。
    /// </summary>
    public Guid ClientId { get; set; }

    /// <summary>
    /// 客户端唯一 ID。
    /// </summary>
    public Guid Cuid { get; set; }

    /// <summary>
    /// 拉取时客户端所属的节点。
    /// </summary>
    public Guid OrgNodeId { get; set; }

    /// <summary>
    /// 类型（<c>ConfigTypes</c> 的名称）。
    /// </summary>
    public string Type { get; set; } = "";

    /// <summary>
    /// 客户端上传的内容（通常是 JSON）。
    /// </summary>
    public string Content { get; set; } = "";

    /// <summary>
    /// 内容长度（字符数）。
    /// </summary>
    public int Length { get; set; }

    /// <summary>
    /// 拉取时间。
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// 拉取的用户。
    /// </summary>
    public Guid? CreatedBy { get; set; }
}

/// <summary>
/// 诊断插件的数据库上下文。
/// </summary>
public sealed class DiagnosticsDbContext(DbContextOptions<DiagnosticsDbContext> options) : PluginDbContext(options)
{
    /// <summary>
    /// 快照。
    /// </summary>
    public DbSet<DiagnosticSnapshot> Snapshots => Set<DiagnosticSnapshot>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<DiagnosticSnapshot>(b =>
        {
            b.ToTable("Snapshots");
            b.Property(s => s.Type).HasMaxLength(32);
            b.HasIndex(s => new { s.ClientId, s.Type, s.CreatedAt });
        });
    }
}

/// <summary>
/// 设计时（<c>dotnet ef migrations add</c>）使用的工厂。
/// </summary>
public sealed class DiagnosticsDbContextFactory : IDesignTimeDbContextFactory<DiagnosticsDbContext>
{
    /// <inheritdoc />
    public DiagnosticsDbContext CreateDbContext(string[] args) =>
        new(PluginDatabase.CreateDesignTimeOptions<DiagnosticsDbContext>(ClassIslandDiagnosticsPlugin.PluginId));
}
