using Aglaea.Plugins.ClassIsland.Core;
using Aglaea.Plugins.ClassIsland.Core.Configs;
using Aglaea.Plugins.ClassIsland.Core.Data;
using Aglaea.Plugins.ClassIsland.Core.Manifests;
using Aglaea.PluginSdk.Data;
using Aglaea.Testing;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Plugins.ClassIsland.Tests;

/// <summary>
/// 核心插件测试共用的数据库、组织树与设置。
/// </summary>
internal sealed class CoreTestContext : IAsyncDisposable
{
    private readonly List<ClassIslandCoreDbContext> _contexts = [];
    private readonly DbContextOptions<ClassIslandCoreDbContext> _options;

    private CoreTestContext(DbContextOptions<ClassIslandCoreDbContext> options) => _options = options;

    public FakeOrgDirectory Org { get; } = new();

    public FakePluginStore<ClassIslandCorePlugin> Store { get; } = new();

    public TestTimeProvider Time { get; } = new();

    public static async Task<CoreTestContext> CreateAsync(PostgresFixture postgres)
    {
        var builder = new DbContextOptionsBuilder<ClassIslandCoreDbContext>();
        PluginDatabase.Configure(builder, ClassIslandCorePlugin.PluginId, typeof(ClassIslandCoreDbContext),
            postgres.CreateDatabaseConnectionString());
        await using (var db = new ClassIslandCoreDbContext(builder.Options))
        {
            await db.Database.MigrateAsync();
        }

        return new CoreTestContext(builder.Options);
    }

    public ClassIslandCoreDbContext NewDb()
    {
        var db = new ClassIslandCoreDbContext(_options);
        lock (_contexts)
        {
            _contexts.Add(db);
        }

        return db;
    }

    public ManifestService NewManifestService()
    {
        var db = NewDb();
        return new ManifestService(db, new EffectiveConfigService(db, Org), Store, Time);
    }

    /// <summary>
    /// 添加一个配置对象并分配给目标。
    /// </summary>
    public async Task<ConfigObject> AssignAsync(ConfigKind kind, string content, ConfigTargetType targetType,
        Guid targetId, Guid? key = null)
    {
        await using var db = new ClassIslandCoreDbContext(_options);
        var id = Guid.NewGuid();
        Time.Advance(TimeSpan.FromSeconds(1));
        var obj = new ConfigObject
        {
            Id = id, Kind = kind, Key = key ?? id, Name = kind.ToString(), Content = content,
            CreatedAt = Time.GetUtcNow(), UpdatedAt = Time.GetUtcNow(),
        };
        db.ConfigObjects.Add(obj);
        db.ConfigAssignments.Add(new ConfigAssignment
        {
            Id = Guid.NewGuid(), ObjectId = id, TargetType = targetType, TargetId = targetId,
            CreatedAt = Time.GetUtcNow(),
        });
        await db.SaveChangesAsync();
        return obj;
    }

    public async Task UpdateContentAsync(Guid objectId, string content)
    {
        await using var db = new ClassIslandCoreDbContext(_options);
        Time.Advance(TimeSpan.FromSeconds(1));
        await db.ConfigObjects.Where(o => o.Id == objectId).ExecuteUpdateAsync(s => s
            .SetProperty(o => o.Content, content)
            .SetProperty(o => o.UpdatedAt, Time.GetUtcNow()));
    }

    public async Task DeleteAsync(Guid objectId)
    {
        await using var db = new ClassIslandCoreDbContext(_options);
        await db.ConfigObjects.Where(o => o.Id == objectId).ExecuteDeleteAsync();
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var db in _contexts)
        {
            await db.DisposeAsync();
        }
    }
}
