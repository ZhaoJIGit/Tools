using HomeAI.Domain.Enums;
using HomeAI.Shared.Time;

namespace HomeAI.Automation.Rules;

public sealed record ConflictDecision(bool Acquired, bool Overridden, string? SkipReason);

/// <summary>
/// 设备级短锁窗口仲裁：优先级高者抢占，优先级低者跳过，相同优先级按策略处理。
/// 仅用于自动化内部并发；手动/AI/场景命令由控制中枢单独审计。
/// </summary>
public sealed class ConflictArbiter
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, LockEntry> _locks = new();
    private readonly IClock _clock;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    public ConflictArbiter(IClock clock, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _clock = clock;
        _delay = delay ?? Task.Delay;
    }

    public TimeSpan LockWindow { get; init; } = TimeSpan.FromSeconds(3);

    public TimeSpan QueueTimeout { get; init; } = TimeSpan.FromSeconds(10);

    public async Task<ConflictDecision> AcquireAsync(
        IEnumerable<Guid> deviceIds,
        int priority,
        ConflictPolicy policy,
        Guid owner,
        CancellationToken cancellationToken = default)
    {
        var targets = deviceIds.Distinct().ToArray();

        if (targets.Length == 0)
        {
            return new ConflictDecision(true, false, null);
        }

        var deadline = _clock.UtcNow + QueueTimeout;
        var overridden = false;

        while (true)
        {
            TimeSpan? waitFor = null;

            lock (_gate)
            {
                PruneExpired();

                var active = targets
                    .Select(id => (Id: id, Entry: _locks.GetValueOrDefault(id)))
                    .Where(item => item.Entry is not null)
                    .Select(item => (item.Id, Entry: item.Entry!))
                    .ToList();

                if (active.Any(item => item.Entry.Priority > priority))
                {
                    return new ConflictDecision(false, false, "conflict_lower_priority");
                }

                var equal = active
                    .Where(item => item.Entry.Priority == priority && item.Entry.Owner != owner)
                    .ToList();

                if (equal.Count > 0)
                {
                    switch (policy)
                    {
                        case ConflictPolicy.Skip:
                            return new ConflictDecision(false, false, "conflict");

                        case ConflictPolicy.Queue:
                            waitFor = equal.Max(item => item.Entry.Until) - _clock.UtcNow;
                            break;
                    }
                }

                if (waitFor is null || waitFor.Value <= TimeSpan.Zero)
                {
                    var now = _clock.UtcNow;
                    overridden |= active.Any(item => item.Entry.Priority < priority);

                    foreach (var id in targets)
                    {
                        _locks[id] = new LockEntry(now + LockWindow, priority, owner);
                    }

                    return new ConflictDecision(true, overridden, null);
                }
            }

            if (_clock.UtcNow >= deadline)
            {
                return new ConflictDecision(false, false, "queue_timeout");
            }

            var remaining = deadline - _clock.UtcNow;
            var pause = waitFor.Value < remaining ? waitFor.Value : remaining;

            if (pause <= TimeSpan.Zero)
            {
                pause = TimeSpan.FromMilliseconds(10);
            }

            await _delay(pause, cancellationToken);
        }
    }

    private void PruneExpired()
    {
        var now = _clock.UtcNow;

        foreach (var id in _locks
                     .Where(item => item.Value.Until <= now)
                     .Select(item => item.Key)
                     .ToList())
        {
            _locks.Remove(id);
        }
    }

    private sealed record LockEntry(DateTimeOffset Until, int Priority, Guid Owner);
}
