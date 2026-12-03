using Aglaea.Testing;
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
    /// <summary>
    /// 测试服务器使用的初始化令牌。
    /// </summary>
    public const string SetupToken = "test-setup-token";

    private readonly string _dataPath = Path.Combine(Path.GetTempPath(), "aglaea-tests", Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting($"ConnectionStrings:{AglaeaDbContext.ConnectionName}", postgres.CreateDatabaseConnectionString());
        builder.UseSetting("Aglaea:DataPath", _dataPath);
        builder.UseSetting("Aglaea:SetupToken", SetupToken);
    }

    /// <summary>
    /// 创建带有访问令牌的客户端。
    /// </summary>
    public HttpClient CreateClient(string accessToken)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", accessToken);
        return client;
    }

    /// <summary>
    /// 在一个新的服务作用域中执行操作。
    /// </summary>
    public async Task<T> WithScopeAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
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
