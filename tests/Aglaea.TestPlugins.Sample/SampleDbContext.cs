using Aglaea.PluginSdk.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Aglaea.TestPlugins.Sample;

public sealed class SampleNote
{
    public int Id { get; set; }

    public required string Text { get; set; }
}

public sealed class SampleDbContext(DbContextOptions<SampleDbContext> options) : PluginDbContext(options)
{
    public const string SamplePluginId = "aglaea.test.sample";

    public DbSet<SampleNote> Notes => Set<SampleNote>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<SampleNote>(b => b.Property(n => n.Text).HasMaxLength(100));
    }
}

public sealed class SampleDbContextFactory : IDesignTimeDbContextFactory<SampleDbContext>
{
    public SampleDbContext CreateDbContext(string[] args) =>
        new(PluginDatabase.CreateDesignTimeOptions<SampleDbContext>(SampleDbContext.SamplePluginId));
}
