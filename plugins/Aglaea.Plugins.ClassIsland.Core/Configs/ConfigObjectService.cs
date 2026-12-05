using System.Text.Json;
using System.Text.Json.Nodes;
using Aglaea.Plugins.ClassIsland.Core.Data;
using Aglaea.Plugins.ClassIsland.Core.Manifests;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Clients;
using Aglaea.PluginSdk.Organization;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Plugins.ClassIsland.Core.Configs;

/// <summary>
/// 管理配置对象与分配。变更后刷新受影响的在线客户端。
/// </summary>
public sealed class ConfigObjectService(
    ClassIslandCoreDbContext db,
    IOrgDirectory org,
    IClientDirectory clients,
    ManifestRefreshQueue refreshQueue,
    TimeProvider time)
{
    /// <summary>
    /// 内容的最大长度（字符）。
    /// </summary>
    public const int MaxContentLength = 4 * 1024 * 1024;

    /// <summary>
    /// 获取配置对象列表（按类型、名称排序）。
    /// </summary>
    public Task<List<ConfigObject>> ListAsync(ConfigKind? kind, CancellationToken cancellationToken = default) =>
        db.ConfigObjects.AsNoTracking()
            .Where(o => kind == null || o.Kind == kind)
            .OrderBy(o => o.Kind).ThenBy(o => o.Name).ThenBy(o => o.Id)
            .ToListAsync(cancellationToken);

    /// <summary>
    /// 获取配置对象。
    /// </summary>
    public async Task<ConfigObject> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        await db.ConfigObjects.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id, cancellationToken)
        ?? throw NotFound();

    /// <summary>
    /// 创建配置对象。
    /// </summary>
    /// <param name="kind">类型。</param>
    /// <param name="name">名称。</param>
    /// <param name="key">档案项的键，为 null 时与对象 ID 相同。非档案项忽略。</param>
    /// <param name="content">JSON 内容。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task<ConfigObject> CreateAsync(ConfigKind kind, string name, Guid? key, string content,
        CancellationToken cancellationToken = default)
    {
        var id = Guid.NewGuid();
        var now = time.GetUtcNow();
        var obj = new ConfigObject
        {
            Id = id,
            Kind = kind,
            Key = kind.IsProfileItem() && key is { } k && k != Guid.Empty ? k : id,
            Name = ValidateName(name),
            Content = ValidateContent(kind, content),
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.ConfigObjects.Add(obj);
        await db.SaveChangesAsync(cancellationToken);
        return obj;
    }

    /// <summary>
    /// 修改配置对象的名称与内容。
    /// </summary>
    public async Task<ConfigObject> UpdateAsync(Guid id, string name, string content,
        CancellationToken cancellationToken = default)
    {
        var obj = await db.ConfigObjects.FirstOrDefaultAsync(o => o.Id == id, cancellationToken) ?? throw NotFound();
        obj.Name = ValidateName(name);
        obj.Content = ValidateContent(obj.Kind, content);
        obj.UpdatedAt = time.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        await RefreshTargetsAsync(obj, cancellationToken);
        return obj;
    }

    /// <summary>
    /// 删除配置对象及其分配。
    /// </summary>
    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var obj = await db.ConfigObjects.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id, cancellationToken)
                  ?? throw NotFound();
        var targets = await GetRefreshTargetsAsync(obj, cancellationToken);
        if (await db.ConfigObjects.Where(o => o.Id == id).ExecuteDeleteAsync(cancellationToken) == 0)
        {
            throw NotFound();
        }

        foreach (var (targetType, targetId) in targets)
        {
            refreshQueue.Enqueue(targetType, targetId);
        }
    }

    /// <summary>
    /// 获取配置对象的分配。
    /// </summary>
    public Task<List<ConfigAssignment>> GetAssignmentsAsync(Guid objectId,
        CancellationToken cancellationToken = default) =>
        db.ConfigAssignments.AsNoTracking().Where(a => a.ObjectId == objectId).OrderBy(a => a.CreatedAt)
            .ToListAsync(cancellationToken);

    /// <summary>
    /// 获取直接分配给某个目标的配置对象。
    /// </summary>
    public async Task<List<(ConfigAssignment Assignment, ConfigObject Object)>> GetTargetAssignmentsAsync(
        ConfigTargetType targetType, Guid targetId, CancellationToken cancellationToken = default)
    {
        var rows = await (
                from a in db.ConfigAssignments
                join o in db.ConfigObjects on a.ObjectId equals o.Id
                where a.TargetType == targetType && a.TargetId == targetId
                orderby o.Kind, o.Name
                select new { a, o })
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        return rows.Select(r => (r.a, r.o)).ToList();
    }

    /// <summary>
    /// 获取分配。
    /// </summary>
    public async Task<ConfigAssignment> GetAssignmentAsync(Guid assignmentId,
        CancellationToken cancellationToken = default) =>
        await db.ConfigAssignments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == assignmentId, cancellationToken)
        ?? throw new DomainException(DomainErrorKind.NotFound, "classisland_assignment_not_found", "分配不存在。");

    /// <summary>
    /// 把配置对象分配给节点或客户端。
    /// </summary>
    public async Task<ConfigAssignment> AssignAsync(Guid objectId, ConfigTargetType targetType, Guid targetId,
        CancellationToken cancellationToken = default)
    {
        if (!await db.ConfigObjects.AnyAsync(o => o.Id == objectId, cancellationToken))
        {
            throw NotFound();
        }

        await EnsureTargetExistsAsync(targetType, targetId, cancellationToken);
        if (await db.ConfigAssignments.AnyAsync(
                a => a.ObjectId == objectId && a.TargetType == targetType && a.TargetId == targetId,
                cancellationToken))
        {
            throw new DomainException(DomainErrorKind.Conflict, "classisland_assignment_exists", "已经分配给该目标。");
        }

        var assignment = new ConfigAssignment
        {
            Id = Guid.NewGuid(),
            ObjectId = objectId,
            TargetType = targetType,
            TargetId = targetId,
            CreatedAt = time.GetUtcNow(),
        };
        db.ConfigAssignments.Add(assignment);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // 并发分配同一目标，或配置对象在此期间被删除。
            throw new DomainException(DomainErrorKind.Conflict, "classisland_assignment_exists", "已经分配给该目标。");
        }

        refreshQueue.Enqueue(targetType, targetId);
        return assignment;
    }

    /// <summary>
    /// 取消分配。
    /// </summary>
    public async Task UnassignAsync(Guid assignmentId, CancellationToken cancellationToken = default)
    {
        var assignment = await GetAssignmentAsync(assignmentId, cancellationToken);
        await db.ConfigAssignments.Where(a => a.Id == assignmentId).ExecuteDeleteAsync(cancellationToken);
        refreshQueue.Enqueue(assignment.TargetType, assignment.TargetId);
    }

    private async Task RefreshTargetsAsync(ConfigObject obj, CancellationToken cancellationToken)
    {
        foreach (var (targetType, targetId) in await GetRefreshTargetsAsync(obj, cancellationToken))
        {
            refreshQueue.Enqueue(targetType, targetId);
        }
    }

    /// <summary>
    /// 对象变化后需要刷新清单的目标。
    /// </summary>
    /// <remarks>
    /// 科目、时间表和课表群可能未直接分配、只是被课表引用（见 <see cref="EffectiveConfigMerger.MissingReferences"/>），
    /// 所以刷新所有分配了档案项的目标；内容未变的客户端不会升版本。
    /// </remarks>
    private async Task<List<(ConfigTargetType, Guid)>> GetRefreshTargetsAsync(ConfigObject obj,
        CancellationToken cancellationToken)
    {
        if (obj.Kind is not (ConfigKind.Subject or ConfigKind.TimeLayout or ConfigKind.ClassPlanGroup))
        {
            return (await GetAssignmentsAsync(obj.Id, cancellationToken))
                .Select(a => (a.TargetType, a.TargetId))
                .ToList();
        }

        var profileKinds = new[]
        {
            ConfigKind.Subject, ConfigKind.TimeLayout, ConfigKind.ClassPlan, ConfigKind.ClassPlanGroup,
        };
        var targets = await (
                from a in db.ConfigAssignments
                join o in db.ConfigObjects on a.ObjectId equals o.Id
                where profileKinds.Contains(o.Kind)
                select new { a.TargetType, a.TargetId })
            .Distinct()
            .ToListAsync(cancellationToken);
        return targets.Select(t => (t.TargetType, t.TargetId)).ToList();
    }

    private async Task EnsureTargetExistsAsync(ConfigTargetType targetType, Guid targetId,
        CancellationToken cancellationToken)
    {
        var exists = targetType switch
        {
            ConfigTargetType.OrgNode => await org.GetAsync(targetId, cancellationToken) != null,
            ConfigTargetType.Client => await clients.GetAsync(targetId, cancellationToken) != null,
            _ => false,
        };
        if (!exists)
        {
            throw new DomainException(DomainErrorKind.NotFound, "classisland_target_not_found", "分配目标不存在。");
        }
    }

    private static string ValidateName(string name)
    {
        name = name.Trim();
        if (name.Length is 0 or > ConfigObject.MaxNameLength)
        {
            throw Invalid($"名称不能为空，且不超过 {ConfigObject.MaxNameLength} 个字符。");
        }

        return name;
    }

    private static string ValidateContent(ConfigKind kind, string content)
    {
        if (content.Length > MaxContentLength)
        {
            throw Invalid("内容过大。");
        }

        JsonNode? node;
        try
        {
            node = JsonNode.Parse(content);
        }
        catch (JsonException)
        {
            throw Invalid("内容不是有效的 JSON。");
        }

        if (node is not JsonObject obj)
        {
            throw Invalid("内容必须是 JSON 对象。");
        }

        if (kind == ConfigKind.Policy && obj.Any(p =>
                p.Value != null && p.Value.GetValueKind() is not (JsonValueKind.True or JsonValueKind.False)))
        {
            throw Invalid("策略的字段值只能是 true、false 或 null（继承）。");
        }

        return obj.ToJsonString();
    }

    private static DomainException Invalid(string message) =>
        new(DomainErrorKind.Invalid, "classisland_config_invalid", message);

    private static DomainException NotFound() =>
        new(DomainErrorKind.NotFound, "classisland_config_not_found", "配置对象不存在。");
}
