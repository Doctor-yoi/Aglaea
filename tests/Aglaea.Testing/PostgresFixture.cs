using Aglaea.Kernel.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Aglaea.Testing;

/// <summary>
/// 在整个测试程序集中共享的 PostgreSQL 容器。每个测试使用其中一个独立的数据库。
/// </summary>
/// <remarks>
/// 在测试程序集中通过 <c>[assembly: AssemblyFixture(typeof(PostgresFixture))]</c> 注册。
/// </remarks>
public sealed class PostgresFixture : IAsyncLifetime
{
    // 每个测试数据库有自己的连接池，空闲连接会保留一段时间，默认的 100 个连接不够用。
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine")
        .WithCommand("-c", "max_connections=1000")
        .Build();

    /// <summary>
    /// 返回一个新的、尚不存在的数据库的连接字符串。数据库在迁移时创建。
    /// </summary>
    public string CreateDatabaseConnectionString() =>
        new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
        {
            Database = "aglaea_" + Guid.NewGuid().ToString("N"),
        }.ConnectionString;

    /// <summary>
    /// 创建一个新数据库并迁移到最新版本，返回该数据库的上下文工厂。
    /// </summary>
    public async Task<Func<AglaeaDbContext>> CreateKernelDatabaseAsync()
    {
        var options = new DbContextOptionsBuilder<AglaeaDbContext>()
            .UseNpgsql(CreateDatabaseConnectionString())
            .Options;
        await using (var db = new AglaeaDbContext(options))
        {
            await db.Database.MigrateAsync();
        }

        return () => new AglaeaDbContext(options);
    }

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}
