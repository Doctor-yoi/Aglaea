using Aglaea.Kernel.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Aglaea.Server.Tests.Infrastructure;

/// <summary>
/// 使用独立数据库与独立数据目录的测试服务器。
/// </summary>
public sealed class AglaeaServerFactory(PostgresFixture postgres) : WebApplicationFactory<Program>
{
    private readonly string _dataPath = Path.Combine(Path.GetTempPath(), "aglaea-tests", Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting($"ConnectionStrings:{AglaeaDbContext.ConnectionName}", postgres.CreateDatabaseConnectionString());
        builder.UseSetting("Aglaea:DataPath", _dataPath);
    }

    /// <summary>
    /// 在一个新的服务作用域中访问数据库。
    /// </summary>
    public async Task<T> WithDbAsync<T>(Func<AglaeaDbContext, Task<T>> action)
    {
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<AglaeaDbContext>());
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (Directory.Exists(_dataPath))
        {
            Directory.Delete(_dataPath, true);
        }
    }
}
