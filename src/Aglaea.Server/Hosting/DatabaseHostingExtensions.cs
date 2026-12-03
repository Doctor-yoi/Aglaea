using Aglaea.Kernel.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Server.Hosting;

/// <summary>
/// 将内核数据库接入 ASP.NET 宿主。
/// </summary>
public static class DatabaseHostingExtensions
{
    /// <summary>
    /// 注册内核数据库上下文，并将数据保护密钥保存到数据库中。连接字符串为 <c>ConnectionStrings:aglaea-db</c>。
    /// </summary>
    public static void AddAglaeaDatabase(this IHostApplicationBuilder builder)
    {
        builder.AddNpgsqlDbContext<AglaeaDbContext>(AglaeaDbContext.ConnectionName);
        builder.Services.AddDataProtection()
            .SetApplicationName("Aglaea")
            .PersistKeysToDbContext<AglaeaDbContext>();
    }

    /// <summary>
    /// 将内核数据库迁移到最新版本。
    /// </summary>
    public static async Task MigrateAglaeaDatabaseAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AglaeaDbContext>();
        var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
        if (pending.Count == 0)
        {
            return;
        }

        app.Logger.LogInformation("正在应用内核数据库迁移：{Migrations}", string.Join(", ", pending));
        await db.Database.MigrateAsync();
    }
}
