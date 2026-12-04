using Aglaea.Kernel.Access;
using Aglaea.Kernel.Auditing;
using Aglaea.Kernel.Clients;
using Aglaea.Kernel.Identity;
using Aglaea.Kernel.Organization;
using Aglaea.Kernel.Plugins;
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

    /// <summary>
    /// 组织树节点。
    /// </summary>
    public DbSet<OrgNode> OrgNodes => Set<OrgNode>();

    /// <summary>
    /// 注册码。
    /// </summary>
    public DbSet<EnrollmentCode> EnrollmentCodes => Set<EnrollmentCode>();

    /// <summary>
    /// 角色。
    /// </summary>
    public DbSet<Role> Roles => Set<Role>();

    /// <summary>
    /// 在组织树节点上授予的角色。
    /// </summary>
    public DbSet<RoleAssignment> RoleAssignments => Set<RoleAssignment>();

    /// <summary>
    /// 客户端。
    /// </summary>
    public DbSet<Client> Clients => Set<Client>();

    /// <summary>
    /// 操作日志。
    /// </summary>
    public DbSet<OperationLog> OperationLogs => Set<OperationLog>();

    /// <summary>
    /// 插件键值存储。
    /// </summary>
    public DbSet<PluginData> PluginData => Set<PluginData>();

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

        builder.Entity<OrgNode>(b =>
        {
            b.ToTable("OrgNodes");
            b.Property(n => n.Name).HasMaxLength(OrgNode.MaxNameLength);
            b.Property(n => n.Kind).HasMaxLength(32);
            b.HasIndex(n => n.Path).IsUnique();
            b.HasIndex(n => new { n.ParentId, n.Name }).IsUnique();
            b.HasOne<OrgNode>().WithMany().HasForeignKey(n => n.ParentId).OnDelete(DeleteBehavior.Restrict);
            b.HasData(new OrgNode
            {
                Id = OrgNode.RootId,
                Name = "全部",
                Kind = OrgNodeKinds.Root,
                Path = "/" + OrgNode.PathSegment(OrgNode.RootId),
                CreatedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
            });
        });

        builder.Entity<EnrollmentCode>(b =>
        {
            b.ToTable("EnrollmentCodes");
            b.Property(c => c.Code).HasMaxLength(16);
            b.Property(c => c.Note).HasMaxLength(200);
            b.HasIndex(c => c.Code).IsUnique();
            b.HasOne(c => c.OrgNode).WithMany().HasForeignKey(c => c.OrgNodeId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Role>(b =>
        {
            b.ToTable("Roles");
            b.Property(r => r.Name).HasMaxLength(Role.MaxNameLength);
            b.Property(r => r.Description).HasMaxLength(Role.MaxDescriptionLength);
            b.HasIndex(r => r.Name).IsUnique();
            b.HasData(new Role
            {
                Id = Role.AdministratorId,
                Name = "管理员",
                Description = "拥有全部权限，包括插件新增的权限。",
                Permissions = [KernelPermissions.All],
                IsBuiltin = true,
                CreatedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
            });
        });

        builder.Entity<RoleAssignment>(b =>
        {
            b.ToTable("RoleAssignments");
            b.HasIndex(a => new { a.UserId, a.RoleId, a.OrgNodeId }).IsUnique();
            b.HasIndex(a => a.OrgNodeId);
            b.HasOne(a => a.User).WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(a => a.Role).WithMany().HasForeignKey(a => a.RoleId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(a => a.OrgNode).WithMany().HasForeignKey(a => a.OrgNodeId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Client>(b =>
        {
            b.ToTable("Clients");
            b.HasIndex(c => c.Cuid).IsUnique();
            b.HasIndex(c => c.OrgNodeId);
            b.HasIndex(c => c.HardwareFingerprint);
            b.HasIndex(c => c.ComputerName);
            b.Property(c => c.BindingId).HasMaxLength(Client.MaxBindingIdLength);
            b.Property(c => c.DisplayName).HasMaxLength(Client.MaxDisplayNameLength);
            b.Property(c => c.Note).HasMaxLength(Client.MaxNoteLength);
            b.Property(c => c.ApprovalState).HasConversion<string>().HasMaxLength(16);
            b.Property(c => c.LastIp).HasMaxLength(64);
            b.Property(c => c.ClientVersion).HasMaxLength(64);
            b.Property(c => c.ComputerName).HasMaxLength(128);
            b.Property(c => c.HardwareFingerprint).HasMaxLength(64);
            b.Property(c => c.Info).HasColumnType("jsonb")
                .HasConversion(ClientInfoJson.Converter, ClientInfoJson.Comparer);
            b.HasOne<OrgNode>().WithMany().HasForeignKey(c => c.OrgNodeId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<EnrollmentCode>().WithMany().HasForeignKey(c => c.EnrollmentCodeId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<OperationLog>(b =>
        {
            b.ToTable("OperationLogs");
            b.HasIndex(l => l.Timestamp);
            b.HasIndex(l => new { l.UserId, l.Timestamp });
            b.HasIndex(l => new { l.Action, l.Timestamp });
            b.HasIndex(l => l.TargetId);
            b.Property(l => l.UserName).HasMaxLength(OperationLog.MaxUserNameLength);
            b.Property(l => l.Source).HasMaxLength(OperationLog.MaxSourceLength);
            b.Property(l => l.Action).HasMaxLength(OperationLog.MaxActionLength);
            b.Property(l => l.Method).HasMaxLength(16);
            b.Property(l => l.Path).HasMaxLength(OperationLog.MaxPathLength);
            b.Property(l => l.TargetType).HasMaxLength(OperationLog.MaxTargetTypeLength);
            b.Property(l => l.TargetId).HasMaxLength(OperationLog.MaxTargetIdLength);
            b.Property(l => l.Summary).HasMaxLength(OperationLog.MaxSummaryLength);
            b.Property(l => l.RouteValues).HasColumnType("jsonb");
            b.Property(l => l.RemoteIp).HasMaxLength(64);
            b.Property(l => l.UserAgent).HasMaxLength(OperationLog.MaxUserAgentLength);
        });

        builder.Entity<PluginData>(b =>
        {
            b.ToTable("PluginData");
            b.HasKey(d => new { d.PluginId, d.Key });
            b.Property(d => d.Key).HasMaxLength(PluginSdk.Data.PluginDatabase.MaxStoreKeyLength);
            b.Property(d => d.Value).HasColumnType("jsonb");
        });
    }
}
