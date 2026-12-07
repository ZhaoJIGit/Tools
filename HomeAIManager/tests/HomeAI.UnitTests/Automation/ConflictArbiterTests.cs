using HomeAI.Automation.Rules;
using HomeAI.Domain.Enums;
using HomeAI.TestSupport;

namespace HomeAI.UnitTests.Automation;

public sealed class ConflictArbiterTests
{
    private static ConflictArbiter CreateArbiter(
        FakeClock clock,
        TimeSpan? lockWindow = null,
        TimeSpan? queueTimeout = null)
        => new(clock, (delay, _) =>
        {
            clock.Advance(delay);
            return Task.CompletedTask;
        })
        {
            LockWindow = lockWindow ?? TimeSpan.FromSeconds(3),
            QueueTimeout = queueTimeout ?? TimeSpan.FromSeconds(10)
        };

    [Fact]
    public async Task Higher_priority_preempts_lower_priority()
    {
        var clock = new FakeClock();
        var arbiter = CreateArbiter(clock);
        var deviceId = Guid.NewGuid();

        var first = await arbiter.AcquireAsync(
            [deviceId], 50, ConflictPolicy.Skip, Guid.NewGuid(), TestContext.Current.CancellationToken);

        var second = await arbiter.AcquireAsync(
            [deviceId], 60, ConflictPolicy.Skip, Guid.NewGuid(), TestContext.Current.CancellationToken);

        Assert.True(first.Acquired);
        Assert.True(second.Acquired);
        Assert.True(second.Overridden);
    }

    [Fact]
    public async Task Lower_priority_is_skipped()
    {
        var clock = new FakeClock();
        var arbiter = CreateArbiter(clock);
        var deviceId = Guid.NewGuid();

        await arbiter.AcquireAsync(
            [deviceId], 80, ConflictPolicy.Override, Guid.NewGuid(), TestContext.Current.CancellationToken);

        var second = await arbiter.AcquireAsync(
            [deviceId], 20, ConflictPolicy.Override, Guid.NewGuid(), TestContext.Current.CancellationToken);

        Assert.False(second.Acquired);
        Assert.Equal("conflict_lower_priority", second.SkipReason);
    }

    [Fact]
    public async Task Equal_priority_uses_skip_policy_by_default()
    {
        var clock = new FakeClock();
        var arbiter = CreateArbiter(clock);
        var deviceId = Guid.NewGuid();

        await arbiter.AcquireAsync(
            [deviceId], 50, ConflictPolicy.Skip, Guid.NewGuid(), TestContext.Current.CancellationToken);

        var second = await arbiter.AcquireAsync(
            [deviceId], 50, ConflictPolicy.Skip, Guid.NewGuid(), TestContext.Current.CancellationToken);

        Assert.False(second.Acquired);
        Assert.Equal("conflict", second.SkipReason);
    }

    [Fact]
    public async Task Equal_priority_override_policy_acquires()
    {
        var clock = new FakeClock();
        var arbiter = CreateArbiter(clock);
        var deviceId = Guid.NewGuid();

        await arbiter.AcquireAsync(
            [deviceId], 50, ConflictPolicy.Override, Guid.NewGuid(), TestContext.Current.CancellationToken);

        var second = await arbiter.AcquireAsync(
            [deviceId], 50, ConflictPolicy.Override, Guid.NewGuid(), TestContext.Current.CancellationToken);

        Assert.True(second.Acquired);
    }

    [Fact]
    public async Task Equal_priority_queue_waits_for_lock_window()
    {
        var clock = new FakeClock();
        var arbiter = CreateArbiter(clock);
        var deviceId = Guid.NewGuid();

        await arbiter.AcquireAsync(
            [deviceId], 50, ConflictPolicy.Queue, Guid.NewGuid(), TestContext.Current.CancellationToken);

        var second = await arbiter.AcquireAsync(
            [deviceId], 50, ConflictPolicy.Queue, Guid.NewGuid(), TestContext.Current.CancellationToken);

        Assert.True(second.Acquired);
        Assert.True(clock.UtcNow >= new DateTimeOffset(2026, 1, 1, 0, 0, 3, TimeSpan.Zero));
    }

    [Fact]
    public async Task Queue_times_out_when_lock_outlives_timeout()
    {
        var clock = new FakeClock();
        var arbiter = CreateArbiter(clock, lockWindow: TimeSpan.FromSeconds(30), queueTimeout: TimeSpan.FromSeconds(5));
        var deviceId = Guid.NewGuid();

        await arbiter.AcquireAsync(
            [deviceId], 50, ConflictPolicy.Queue, Guid.NewGuid(), TestContext.Current.CancellationToken);

        var second = await arbiter.AcquireAsync(
            [deviceId], 50, ConflictPolicy.Queue, Guid.NewGuid(), TestContext.Current.CancellationToken);

        Assert.False(second.Acquired);
        Assert.Equal("queue_timeout", second.SkipReason);
    }
}
