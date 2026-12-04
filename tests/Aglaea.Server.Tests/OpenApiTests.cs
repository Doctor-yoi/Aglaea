using Aglaea.Testing;
using System.Text.Json;
using Aglaea.Server.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;

namespace Aglaea.Server.Tests;

public sealed class OpenApiTests(PostgresFixture postgres)
{
    [Fact]
    public async Task DocumentDescribesApiEndpoints()
    {
        // Web 前端的 API 客户端由 worma 根据此文档生成。OpenAPI 文档只在开发环境中提供。
        await using var factory = new AglaeaServerFactory(postgres);
        await using var development = factory.WithWebHostBuilder(b => b.UseEnvironment("Development"));
        using var client = development.CreateClient();

        var json = await client.GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken);
        using var document = JsonDocument.Parse(json);
        var paths = document.RootElement.GetProperty("paths");

        foreach (var path in new[]
                 {
                     "/api/v1/system/info", "/api/v1/setup", "/api/v1/auth/login", "/api/v1/auth/refresh",
                     "/api/v1/auth/me", "/api/v1/auth/2fa/enable", "/api/v1/org/nodes",
                     "/api/v1/org/nodes/{id}/enrollment-codes", "/api/v1/auth/me/access", "/api/v1/roles",
                     "/api/v1/role-assignments", "/api/v1/users", "/api/v1/permissions", "/api/v1/clients",
                     "/api/v1/clients/{id}", "/api/v1/clients/{id}/capabilities", "/api/v1/clients/{id}/merge",
                     "/api/v1/org/nodes/{id}/client-summary", "/api/v1/operation-logs", "/api/v1/plugins",
                     "/api/v1/plugins/{id}", "/api/v1/plugins/web-entries",
                 })
        {
            Assert.True(paths.TryGetProperty(path, out _), $"OpenAPI 文档中缺少 {path}。");
        }
    }
}
