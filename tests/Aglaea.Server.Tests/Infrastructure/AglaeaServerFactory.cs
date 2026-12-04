using Aglaea.Testing;
using Aglaea.Kernel.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Aglaea.Server.Tests.Infrastructure;

/// <summary>
/// 使用独立数据库与独立数据目录的测试服务器。
/// </summary>
public sealed class AglaeaServerFactory : WebApplicationFactory<Program>
{
    /// <summary>
    /// 测试服务器使用的初始化令牌。
    /// </summary>
    public const string SetupToken = "test-setup-token";

    private readonly string _connectionString;
    private readonly string _dataPath;
    private readonly string? _builtinPluginsPath;
    private bool _ownsData = true;

    /// <param name="postgres">数据库容器。</param>
    /// <param name="builtinPluginsPath">内置插件目录。为 null 时不加载内置插件。</param>
    public AglaeaServerFactory(PostgresFixture postgres, string? builtinPluginsPath = null)
        : this(postgres.CreateDatabaseConnectionString(),
            Path.Combine(Path.GetTempPath(), "aglaea-tests", Guid.NewGuid().ToString("N")), builtinPluginsPath)
    {
    }

    private AglaeaServerFactory(string connectionString, string dataPath, string? builtinPluginsPath)
    {
        _connectionString = connectionString;
        _dataPath = dataPath;
        _builtinPluginsPath = builtinPluginsPath;
    }

    /// <summary>
    /// 随服务器构建的内置插件（ClassIsland 核心与绑定插件）在测试输出中的目录。
    /// </summary>
    public static string ServerBuiltinPluginsPath => Path.Combine(AppContext.BaseDirectory, "builtin-plugins");

    /// <summary>
    /// 数据目录（插件目录位于其下的 <c>plugins</c>）。
    /// </summary>
    public string DataPath => _dataPath;

    /// <summary>
    /// 模拟重启：停止当前服务器，返回使用同一数据库与数据目录的新服务器。
    /// </summary>
    public async Task<AglaeaServerFactory> RestartAsync()
    {
        _ownsData = false;
        await DisposeAsync();
        return new AglaeaServerFactory(_connectionString, _dataPath, _builtinPluginsPath);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting($"ConnectionStrings:{AglaeaDbContext.ConnectionName}", _connectionString);
        builder.UseSetting("Aglaea:DataPath", _dataPath);
        builder.UseSetting("Aglaea:SetupToken", SetupToken);
        // 默认不加载内置插件，使测试只依赖内核。
        builder.UseSetting("Aglaea:Plugins:BuiltinPath",
            _builtinPluginsPath ?? Path.Combine(_dataPath, "no-builtin-plugins"));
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
        if (_ownsData && Directory.Exists(_dataPath))
        {
            Directory.Delete(_dataPath, true);
        }
    }
}
