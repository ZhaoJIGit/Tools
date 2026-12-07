using HomeAI.Shared.Ids;
using HomeAI.Shared.Time;

namespace HomeAI.UnitTests.Shared;

public sealed class TimeAndIdTests
{
    [Fact]
    public void SystemClock_returns_utc_time_close_to_now()
    {
        IClock clock = new SystemClock();

        var delta = (clock.UtcNow - DateTimeOffset.UtcNow).Duration();

        Assert.True(delta < TimeSpan.FromSeconds(5), $"clock drift too large: {delta}");
        Assert.Equal(TimeSpan.Zero, clock.UtcNow.Offset);
    }

    [Fact]
    public void Guid_id_generator_produces_uuid_v7()
    {
        var generator = new GuidIdGenerator();

        var first = generator.NewId();
        var second = generator.NewId();

        Assert.NotEqual(Guid.Empty, first);
        Assert.Equal(7, first.Version);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Guid_id_generator_embeds_non_decreasing_timestamp()
    {
        var generator = new GuidIdGenerator();
        var ids = Enumerable.Range(0, 100).Select(_ => generator.NewId()).ToList();

        // UUIDv7 的前 48 位是毫秒时间戳；Guid.ToString("N") 为大端十六进制表示。
        var timestamps = ids
            .Select(id => Convert.ToInt64(id.ToString("N")[..12], 16))
            .ToList();

        Assert.Equal(timestamps.OrderBy(x => x).ToList(), timestamps);
    }
}
