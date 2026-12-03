using Aglaea.Kernel.Identity;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Kernel.Data;

/// <summary>
/// 内核数据库上下文。内核的表位于 <c>public</c> schema，插件使用各自独立的 schema。
/// </summary>
/// <remarks>
/// 只使用 Identity 的用户相关表。角色由内核的 RBAC 模块实现：角色在组织树节点上授予，不使用 Identity 的全局角色。
/// </remarks>
public class AglaeaDbContext(DbContextOptions<AglaeaDbContext> options)
    : IdentityUserContext<AglaeaUser, Guid>(options), IDataProtectionKeyContext
{
    /// <summary>
    /// 连接字符串名称。
    /// </summary>
    public const string ConnectionName = "aglaea-db";

    /// <summary>
    /// ASP.NET Core 数据保护密钥。保存在数据库中，使令牌在服务器重启或重新部署后仍然有效。
    /// </summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<AglaeaUser>(b =>
        {
            b.ToTable("Users");
            b.Property(u => u.DisplayName).HasMaxLength(64);
            // 保证全局只有一个 root 用户，防止并发初始化时创建多个。
            b.HasIndex(u => u.IsRoot).IsUnique().HasFilter("\"IsRoot\"");
        });
        builder.Entity<Microsoft.AspNetCore.Identity.IdentityUserClaim<Guid>>().ToTable("UserClaims");
        builder.Entity<Microsoft.AspNetCore.Identity.IdentityUserLogin<Guid>>().ToTable("UserLogins");
        builder.Entity<Microsoft.AspNetCore.Identity.IdentityUserToken<Guid>>().ToTable("UserTokens");
        builder.Entity<DataProtectionKey>().ToTable("DataProtectionKeys");
    }
}
