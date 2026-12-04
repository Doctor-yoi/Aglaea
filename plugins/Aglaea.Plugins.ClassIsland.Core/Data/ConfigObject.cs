using Aglaea.Plugins.ClassIsland.Core.Configs;

namespace Aglaea.Plugins.ClassIsland.Core.Data;

/// <summary>
/// 配置对象。内容直接保存 ClassIsland 模型的 JSON，原样往返，不丢失附加设置等未知字段。
/// </summary>
public sealed class ConfigObject
{
    /// <summary>
    /// 名称的最大长度。
    /// </summary>
    public const int MaxNameLength = 128;

    /// <summary>
    /// ID。
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// 类型。
    /// </summary>
    public ConfigKind Kind { get; set; }

    /// <summary>
    /// 档案项在客户端档案中的键（ClassIsland 中科目、时间表等的 ID）。不同层级的对象可以使用相同的键，近的覆盖远的。
    /// 非档案项与 <see cref="Id"/> 相同。
    /// </summary>
    public Guid Key { get; set; }

    /// <summary>
    /// 管理员看到的名称。
    /// </summary>
    public string Name { get; set; } = "";

    /// <summary>
    /// JSON 内容。
    /// </summary>
    public string Content { get; set; } = "{}";

    /// <summary>
    /// 创建时间。
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// 最后修改时间。
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// 分配目标的类型。
/// </summary>
public enum ConfigTargetType
{
    /// <summary>
    /// 组织节点，对整个子树生效。
    /// </summary>
    OrgNode,

    /// <summary>
    /// 单个客户端。
    /// </summary>
    Client,
}

/// <summary>
/// 把配置对象分配给组织节点或客户端。
/// </summary>
public sealed class ConfigAssignment
{
    /// <summary>
    /// ID。
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// 配置对象 ID。
    /// </summary>
    public Guid ObjectId { get; set; }

    /// <summary>
    /// 目标类型。
    /// </summary>
    public ConfigTargetType TargetType { get; set; }

    /// <summary>
    /// 目标 ID：节点 ID 或客户端 ID。
    /// </summary>
    public Guid TargetId { get; set; }

    /// <summary>
    /// 创建时间。
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// 客户端某个清单数据源的内容哈希与版本。内容哈希变化时版本加一。
/// </summary>
public sealed class ManifestState
{
    /// <summary>
    /// 客户端 ID。
    /// </summary>
    public Guid ClientId { get; set; }

    /// <summary>
    /// 数据源，见 <see cref="Manifests.ManifestSources"/>。
    /// </summary>
    public string Source { get; set; } = "";

    /// <summary>
    /// 内容的 SHA-256 哈希（十六进制）。
    /// </summary>
    public string Hash { get; set; } = "";

    /// <summary>
    /// 版本，从 1 开始。
    /// </summary>
    public int Version { get; set; }

    /// <summary>
    /// 最后修改时间。
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; }
}
