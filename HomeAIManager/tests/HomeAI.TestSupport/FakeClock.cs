using HomeAI.Shared.Time;

namespace HomeAI.TestSupport;

/// <summary>
/// 可控时钟，用于自动化、for-duration、冷却等时间相关测试。
/// </summary>
public sealed class FakeClock : IClock
{
    public FakeClock(DateTimeOffset utcNow)
    {
        UtcNow = utcNow;
    }

    public FakeClock()
        : this(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero))
    {
    }

    public DateTimeOffset UtcNow { get; private set; }

    public void Advance(TimeSpan delta) => UtcNow = UtcNow.Add(delta);

    public void AdvanceSeconds(double seconds) => Advance(TimeSpan.FromSeconds(seconds));

    public void Set(DateTimeOffset value) => UtcNow = value;
}
