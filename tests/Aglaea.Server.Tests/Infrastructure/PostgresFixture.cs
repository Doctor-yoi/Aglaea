using Aglaea.Server.Tests.Infrastructure;
using Npgsql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(PostgresFixture))]

namespace Aglaea.Server.Tests.Infrastructure;

/// <summary>
/// 在整个测试程序集中共享的 PostgreSQL 容器。每个测试服务器使用其中一个独立的数据库。
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

    /// <summary>
    /// 返回一个新的、尚不存在的数据库的连接字符串。数据库由服务器启动时的迁移创建。
    /// </summary>
    public string CreateDatabaseConnectionString() =>
        new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
        {
            Database = "aglaea_" + Guid.NewGuid().ToString("N"),
        }.ConnectionString;

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}
