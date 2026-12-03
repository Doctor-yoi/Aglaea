namespace Aglaea.Kernel.Organization;

/// <summary>
/// 组织树节点，如学校、年级、班级。
/// </summary>
/// <remarks>
/// 组织树只有一个根节点（<see cref="RootId"/>），在根节点上授予的角色对整个组织生效。
/// </remarks>
public class OrgNode
{
    /// <summary>
    /// 根节点 ID。根节点由数据库迁移创建，可以重命名，但不能移动或删除。
    /// </summary>
    public static readonly Guid RootId = new("a91ae4a0-0000-4000-8000-000000000001");

    /// <summary>
    /// 根节点路径。
    /// </summary>
    public static readonly string RootPath = "/" + PathSegment(RootId);

    /// <summary>
    /// 节点名称的最大长度。
    /// </summary>
    public const int MaxNameLength = 64;

    /// <summary>
    /// 节点 ID。
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// 父节点 ID。根节点为 <c>null</c>。
    /// </summary>
    public Guid? ParentId { get; set; }

    /// <summary>
    /// 节点名称。在同一父节点下唯一。
    /// </summary>
    public string Name { get; set; } = "";

    /// <summary>
    /// 节点类型，见 <see cref="OrgNodeKinds"/>。也可以使用自定义类型。
    /// </summary>
    public string Kind { get; set; } = OrgNodeKinds.Group;

    /// <summary>
    /// 在同级节点中的排序，升序排列。
    /// </summary>
    public int SortOrder { get; set; }

    /// <summary>
    /// 从根节点到本节点的路径，形如 <c>/{根节点 ID}/{子节点 ID}/</c>。用于查询子树，由内核维护。
    /// </summary>
    public string Path { get; set; } = "";

    /// <summary>
    /// 创建时间。
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// 节点深度。根节点为 0。
    /// </summary>
    public int Depth => Path.Count(c => c == '/') - 2;

    internal static string PathSegment(Guid id) => id.ToString("N") + "/";
}

/// <summary>
/// 内置的组织树节点类型。
/// </summary>
public static class OrgNodeKinds
{
    public const string Root = "root";
    public const string School = "school";
    public const string Grade = "grade";
    public const string Class = "class";
    public const string Group = "group";
}
