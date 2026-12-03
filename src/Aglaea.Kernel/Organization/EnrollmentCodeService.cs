using Aglaea.PluginSdk;
using Aglaea.Kernel.Data;
using Microsoft.EntityFrameworkCore;

namespace Aglaea.Kernel.Organization;

/// <summary>
/// 兑换注册码的结果。
/// </summary>
/// <param name="CodeId">注册码 ID。</param>
/// <param name="OrgNodeId">客户端应归入的节点 ID。</param>
/// <param name="RequiresApproval">客户端是否需要管理员审批。</param>
public record EnrollmentResult(Guid CodeId, Guid OrgNodeId, bool RequiresApproval);

/// <summary>
/// 注册码的管理与兑换。
/// </summary>
public sealed class EnrollmentCodeService(AglaeaDbContext db, TimeProvider time)
{
    private const int MaxGenerateAttempts = 5;

    /// <summary>
    /// 获取节点的注册码，按创建时间倒序排列。
    /// </summary>
    public async Task<IReadOnlyList<EnrollmentCode>> ListAsync(Guid orgNodeId,
        CancellationToken cancellationToken = default) =>
        await db.EnrollmentCodes.AsNoTracking()
            .Where(c => c.OrgNodeId == orgNodeId)
            .OrderByDescending(c => c.CreatedAt)
            .ToListAsync(cancellationToken);

    /// <summary>
    /// 获取注册码。
    /// </summary>
    /// <exception cref="DomainException">注册码不存在。</exception>
    public async Task<EnrollmentCode> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        await db.EnrollmentCodes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, cancellationToken)
        ?? throw NotFound();

    /// <summary>
    /// 为节点创建注册码。
    /// </summary>
    /// <exception cref="DomainException">节点不存在，或参数无效。</exception>
    public async Task<EnrollmentCode> CreateAsync(Guid orgNodeId, bool requiresApproval,
        DateTimeOffset? expiresAt = null, int? maxUses = null, string? note = null, Guid? createdByUserId = null,
        CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        if (expiresAt != null && expiresAt <= now)
        {
            throw Invalid("enrollment_code_expiry_invalid", "过期时间必须晚于当前时间。");
        }

        if (maxUses is < 1)
        {
            throw Invalid("enrollment_code_max_uses_invalid", "最大使用次数至少为 1。");
        }

        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (note?.Length > 200)
        {
            throw Invalid("enrollment_code_note_invalid", "备注不能超过 200 个字符。");
        }

        if (!await db.OrgNodes.AnyAsync(n => n.Id == orgNodeId, cancellationToken))
        {
            throw new DomainException(DomainErrorKind.NotFound, "org_node_not_found", "节点不存在。");
        }

        for (var attempt = 1; ; attempt++)
        {
            var code = new EnrollmentCode
            {
                Id = Guid.CreateVersion7(),
                Code = EnrollmentCodeFormat.Generate(),
                OrgNodeId = orgNodeId,
                Note = note,
                RequiresApproval = requiresApproval,
                ExpiresAt = expiresAt?.ToUniversalTime(),
                MaxUses = maxUses,
                CreatedByUserId = createdByUserId,
                CreatedAt = now,
            };
            db.EnrollmentCodes.Add(code);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return code;
            }
            catch (DbUpdateException e) when (e.IsUniqueViolation() && attempt < MaxGenerateAttempts)
            {
                // 随机生成的注册码与已有注册码重复，换一个重试。
                db.Entry(code).State = EntityState.Detached;
            }
        }
    }

    /// <summary>
    /// 作废注册码。已经使用此注册码加入的客户端不受影响。
    /// </summary>
    /// <exception cref="DomainException">注册码不存在。</exception>
    public async Task RevokeAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var updated = await db.EnrollmentCodes.Where(c => c.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.IsRevoked, true), cancellationToken);
        if (updated == 0)
        {
            throw NotFound();
        }
    }

    /// <summary>
    /// 兑换注册码：校验注册码可用并增加使用次数。由客户端绑定在客户端注册时调用。
    /// </summary>
    /// <remarks>
    /// 注册码不存在、已作废、已过期或已用完时抛出同一个错误，不向客户端透露具体原因。
    /// </remarks>
    /// <exception cref="DomainException">注册码无效。</exception>
    public async Task<EnrollmentResult> RedeemAsync(string input, CancellationToken cancellationToken = default)
    {
        var code = EnrollmentCodeFormat.Normalize(input) ?? throw InvalidCode();
        var now = time.GetUtcNow();

        // 条件更新保证并发兑换时不会超过最大使用次数。
        var updated = await db.EnrollmentCodes
            .Where(c => c.Code == code && !c.IsRevoked
                                       && (c.ExpiresAt == null || c.ExpiresAt > now)
                                       && (c.MaxUses == null || c.UsedCount < c.MaxUses))
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.UsedCount, c => c.UsedCount + 1), cancellationToken);
        if (updated == 0)
        {
            throw InvalidCode();
        }

        return await db.EnrollmentCodes.AsNoTracking()
            .Where(c => c.Code == code)
            .Select(c => new EnrollmentResult(c.Id, c.OrgNodeId, c.RequiresApproval))
            .SingleAsync(cancellationToken);
    }

    private static DomainException NotFound() =>
        new(DomainErrorKind.NotFound, "enrollment_code_not_found", "注册码不存在。");

    private static DomainException InvalidCode() =>
        new(DomainErrorKind.Invalid, "enrollment_code_invalid", "注册码无效或已失效。");

    private static DomainException Invalid(string code, string message) =>
        new(DomainErrorKind.Invalid, code, message);
}
