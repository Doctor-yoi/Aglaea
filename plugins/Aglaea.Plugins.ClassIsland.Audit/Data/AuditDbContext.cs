using Aglaea.PluginSdk.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Aglaea.Plugins.ClassIsland.Audit.Data;

/// <summary>
/// 客户端上报的一条审计事件。
/// </summary>
public sealed class ClientAuditRecord
{
    /// <summary>
    /// 自增 ID，按收到的顺序递增。
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// 客户端 ID。
    /// </summary>
    public Guid ClientId { get; set; }

    /// <summary>
    /// 客户端唯一 ID。
    /// </summary>
    public Guid Cuid { get; set; }

    /// <summary>
    /// 事件发生时客户端所属的节点。
    /// </summary>
    public Guid OrgNodeId { get; set; }

    /// <summary>
    /// 事件类型（<c>AuditEvents</c> 的名称）。
    /// </summary>
    public string Event { get; set; } = "";

    /// <summary>
    /// 事件内容（protobuf 消息转换成的 JSON），没有内容时为 null。
    /// </summary>
    public string? Details { get; set; }

    /// <summary>
    /// 客户端记录的事件时间。
    /// </summary>
    public DateTimeOffset Timestamp { get; set; }

    /// <summary>
    /// 服务器收到事件的时间。
    /// </summary>
    public DateTimeOffset ReceivedAt { get; set; }
}

/// <summary>
/// 审计插件的数据库上下文。
/// </summary>
public sealed class AuditDbContext(DbContextOptions<AuditDbContext> options) : PluginDbContext(options)
{
    /// <summary>
    /// 审计事件。
    /// </summary>
    public DbSet<ClientAuditRecord> Records => Set<ClientAuditRecord>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<ClientAuditRecord>(b =>
        {
            b.ToTable("Records");
            b.Property(r => r.Event).HasMaxLength(64);
            b.Property(r => r.Details).HasColumnType("jsonb");
            b.HasIndex(r => new { r.OrgNodeId, r.Id });
            b.HasIndex(r => new { r.ClientId, r.Id });
            b.HasIndex(r => r.ReceivedAt);
        });
    }
}

/// <summary>
/// 设计时（<c>dotnet ef migrations add</c>）使用的工厂。
/// </summary>
public sealed class AuditDbContextFactory : IDesignTimeDbContextFactory<AuditDbContext>
{
    /// <inheritdoc />
    public AuditDbContext CreateDbContext(string[] args) =>
        new(PluginDatabase.CreateDesignTimeOptions<AuditDbContext>(ClassIslandAuditPlugin.PluginId));
}
