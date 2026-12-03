using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Aglaea.Kernel.Data;

/// <summary>
/// 供 <c>dotnet ef</c> 在设计时创建上下文。生成迁移不需要连接数据库。
/// </summary>
internal sealed class AglaeaDbContextFactory : IDesignTimeDbContextFactory<AglaeaDbContext>
{
    public AglaeaDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AglaeaDbContext>()
            .UseNpgsql("Host=localhost;Database=aglaea")
            .Options);
}
