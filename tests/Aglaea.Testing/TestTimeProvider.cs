namespace Aglaea.Testing;

/// <summary>
/// 可手动调整当前时间的 <see cref="TimeProvider"/>。
/// </summary>
public sealed class TestTimeProvider(DateTimeOffset now) : TimeProvider
{
    public TestTimeProvider() : this(new DateTimeOffset(2026, 9, 1, 8, 0, 0, TimeSpan.Zero))
    {
    }

    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;

    public void Advance(TimeSpan duration) => Now += duration;
}
