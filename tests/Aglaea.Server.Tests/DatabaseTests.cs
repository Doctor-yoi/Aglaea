using Aglaea.Testing;
using System.Net.Http.Json;
using Aglaea.Server.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Server.Tests;

public sealed class DatabaseTests(PostgresFixture postgres)
{
    [Fact]
    public async Task ServerCreatesAndMigratesDatabaseOnStartup()
    {
        await using var factory = new AglaeaServerFactory(postgres);
        using var client = factory.CreateClient();

        var info = await client.GetFromJsonAsync<SystemInfo>("/api/v1/system/info",
            TestContext.Current.CancellationToken);
        Assert.Equal("Aglaea", info!.Name);

        var pending = await factory.WithDbAsync(db => db.Database.GetPendingMigrationsAsync());
        Assert.Empty(pending);
        var applied = await factory.WithDbAsync(db => db.Database.GetAppliedMigrationsAsync());
        Assert.NotEmpty(applied);
    }
}
