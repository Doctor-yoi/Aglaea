using Aglaea.PluginSdk.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Aglaea.Plugins.ClassIsland.Notifications.Data;

/// <summary>
/// 集控通知插件的数据库上下文。
/// </summary>
public sealed class NotificationsDbContext(DbContextOptions<NotificationsDbContext> options)
    : PluginDbContext(options)
{
    /// <summary>
    /// 定时通知。
    /// </summary>
    public DbSet<NotificationSchedule> Schedules => Set<NotificationSchedule>();

    /// <summary>
    /// 发送记录。
    /// </summary>
    public DbSet<NotificationRecord> Records => Set<NotificationRecord>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<NotificationSchedule>(b =>
        {
            b.ToTable("Schedules");
            b.Property(s => s.Name).HasMaxLength(NotificationSchedule.MaxNameLength);
            b.Property(s => s.Recurrence).HasConversion<string>().HasMaxLength(16);
            b.Property(s => s.TimeZone).HasMaxLength(64);
            b.OwnsOne(s => s.Content, c => c.ToJson());
            b.HasIndex(s => s.NextRunAt);
        });
        modelBuilder.Entity<NotificationRecord>(b =>
        {
            b.ToTable("Records");
            b.Property(r => r.ScheduleName).HasMaxLength(NotificationSchedule.MaxNameLength);
            b.OwnsOne(r => r.Content, c => c.ToJson());
            b.OwnsMany(r => r.Deliveries, d =>
            {
                d.ToJson();
                d.Property(x => x.Status).HasConversion<string>();
            });
            b.HasIndex(r => r.SentAt);
            b.HasIndex(r => r.ScheduleId);
        });
    }
}

/// <summary>
/// 设计时（<c>dotnet ef migrations add</c>）使用的工厂。
/// </summary>
public sealed class NotificationsDbContextFactory : IDesignTimeDbContextFactory<NotificationsDbContext>
{
    /// <inheritdoc />
    public NotificationsDbContext CreateDbContext(string[] args) =>
        new(PluginDatabase.CreateDesignTimeOptions<NotificationsDbContext>(ClassIslandNotificationsPlugin.PluginId));
}
