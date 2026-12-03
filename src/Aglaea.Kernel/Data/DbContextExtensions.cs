using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Aglaea.Kernel.Data;

internal static class DbContextExtensions
{
    /// <summary>
    /// 在事务中执行操作，并通过执行策略在暂时性错误时重试。重试前清空变更跟踪器，避免重复添加实体。
    /// </summary>
    /// <param name="db">数据库上下文。</param>
    /// <param name="advisoryLockKey">如果不为 <c>null</c>，在事务开始时获取此事务级咨询锁，使同类操作串行执行。</param>
    /// <param name="action">要执行的操作。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public static Task<T> InTransactionAsync<T>(this DbContext db, long? advisoryLockKey, Func<Task<T>> action,
        CancellationToken cancellationToken)
    {
        var attempt = 0;
        return db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            if (attempt++ > 0)
            {
                db.ChangeTracker.Clear();
            }

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            if (advisoryLockKey is { } key)
            {
                await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({key})", cancellationToken);
            }

            var result = await action();
            await transaction.CommitAsync(cancellationToken);
            return result;
        });
    }

    /// <summary>
    /// 判断异常是否由违反外键约束引起。
    /// </summary>
    public static bool IsForeignKeyViolation(this DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation };

    /// <summary>
    /// 判断异常是否由违反唯一约束引起。
    /// </summary>
    public static bool IsUniqueViolation(this DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
