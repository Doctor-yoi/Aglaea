using Aglaea.Kernel.Identity;
using Aglaea.Kernel.Organization;

namespace Aglaea.Kernel.Access;

/// <summary>
/// 角色：一组权限点。角色本身是全局的，通过 <see cref="RoleAssignment"/> 在组织树节点上授予用户。
/// </summary>
public class Role
{
    /// <summary>
    /// 内置管理员角色的 ID。该角色拥有通配权限，不能修改或删除。
    /// </summary>
    public static readonly Guid AdministratorId = new("a91ae4a0-0000-4000-8000-000000000101");

    public const int MaxNameLength = 64;
    public const int MaxDescriptionLength = 200;

    public Guid Id { get; set; }

    /// <summary>
    /// 角色名称，全局唯一。
    /// </summary>
    public string Name { get; set; } = "";

    public string? Description { get; set; }

    /// <summary>
    /// 角色包含的权限点 ID。
    /// </summary>
    public List<string> Permissions { get; set; } = [];

    /// <summary>
    /// 是否为内置角色。内置角色不能删除，也不能修改权限。
    /// </summary>
    public bool IsBuiltin { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// 在组织树节点上为用户授予的角色，对该节点的整个子树生效。
/// </summary>
public class RoleAssignment
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public AglaeaUser User { get; set; } = null!;

    public Guid RoleId { get; set; }

    public Role Role { get; set; } = null!;

    public Guid OrgNodeId { get; set; }

    public OrgNode OrgNode { get; set; } = null!;

    /// <summary>
    /// 授予者的用户 ID。
    /// </summary>
    public Guid? CreatedByUserId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
