using HomeAI.Automation.Scheduling;
using HomeAI.Domain.Entities;
using HomeAI.Domain.Enums;
using HomeAI.Infrastructure.Persistence;
using HomeAI.Shared.Time;
using Microsoft.EntityFrameworkCore;

namespace HomeAI.Infrastructure.Scheduling;

public sealed class EfScheduledJobStore : IScheduledJobStore
{
    private readonly HomeAIDbContext _db;
    private readonly IClock _clock;

    public EfScheduledJobStore(HomeAIDbContext db, IClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<Guid> EnqueueAsync(
        ScheduledAction action,
        DateTimeOffset runAt,
        CancellationToken cancellationToken = default)
    {
        var job = new ScheduledJob
        {
            HomeId = action.HomeId,
            SourceType = action.SourceType,
            SourceId = action.SourceId,
            RunAt = runAt.ToUniversalTime(),
            PayloadJson = action.PayloadJson,
            Status = ScheduledJobStatus.Pending,
            Attempts = 0
        };

        _db.ScheduledJobs.Add(job);
        await _db.SaveChangesAsync(cancellationToken);
        return job.Id;
    }

    public async Task<IReadOnlyList<ScheduledJobDescriptor>> ClaimDueAsync(
        DateTimeOffset now,
        int limit,
        CancellationToken cancellationToken = default)
    {
        if (limit <= 0)
        {
            return [];
        }

        // SQLite 提供程序不支持 DateTimeOffset 比较下推，先取 Pending 再在内存中筛选到期任务。
        var pending = await _db.ScheduledJobs
            .Where(job => job.Status == ScheduledJobStatus.Pending)
            .ToListAsync(cancellationToken);

        var candidates = pending
            .Where(job => job.RunAt <= now)
            .OrderBy(job => job.RunAt)
            .Take(limit)
            .ToList();

        var claimed = new List<ScheduledJobDescriptor>(candidates.Count);

        foreach (var candidate in candidates)
        {
            var affected = await _db.ScheduledJobs
                .Where(job => job.Id == candidate.Id && job.Status == ScheduledJobStatus.Pending)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(job => job.Status, ScheduledJobStatus.Claimed)
                        .SetProperty(job => job.Attempts, job => job.Attempts + 1)
                        .SetProperty(job => job.UpdatedAt, now),
                    cancellationToken);

            if (affected == 0)
            {
                continue;
            }

            claimed.Add(new ScheduledJobDescriptor(
                candidate.Id,
                candidate.HomeId,
                candidate.SourceType,
                candidate.SourceId,
                candidate.RunAt,
                candidate.PayloadJson,
                ScheduledJobStatus.Claimed,
                candidate.Attempts + 1,
                candidate.LastError,
                candidate.CreatedAt,
                now));
        }

        return claimed;
    }

    public Task MarkDoneAsync(
        Guid jobId,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
        => _db.ScheduledJobs
            .Where(job => job.Id == jobId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(job => job.Status, ScheduledJobStatus.Done)
                    .SetProperty(job => job.LastError, (string?)null)
                    .SetProperty(job => job.UpdatedAt, now),
                cancellationToken);

    public Task MarkFailedAsync(
        Guid jobId,
        string error,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
        => _db.ScheduledJobs
            .Where(job => job.Id == jobId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(job => job.Status, ScheduledJobStatus.Failed)
                    .SetProperty(job => job.LastError, Truncate(error, 500))
                    .SetProperty(job => job.UpdatedAt, now),
                cancellationToken);

    public Task CancelAsync(
        Guid jobId,
        CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;

        return _db.ScheduledJobs
            .Where(job => job.Id == jobId
                && (job.Status == ScheduledJobStatus.Pending || job.Status == ScheduledJobStatus.Claimed))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(job => job.Status, ScheduledJobStatus.Cancelled)
                    .SetProperty(job => job.UpdatedAt, now),
                cancellationToken);
    }

    public async Task<int> RecoverInterruptedAsync(
        DateTimeOffset now,
        TimeSpan missedGrace,
        CancellationToken cancellationToken = default)
    {
        var claimed = await _db.ScheduledJobs
            .Where(job => job.Status == ScheduledJobStatus.Claimed)
            .ToListAsync(cancellationToken);

        var reclaimed = 0;

        if (claimed.Count > 0)
        {
            var claimedIds = claimed.Select(job => job.Id).ToList();
            reclaimed = await _db.ScheduledJobs
                .Where(job => claimedIds.Contains(job.Id))
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(job => job.Status, ScheduledJobStatus.Pending)
                        .SetProperty(job => job.UpdatedAt, now),
                    cancellationToken);
        }

        var cutoff = now - missedGrace;

        var pending = await _db.ScheduledJobs
            .Where(job => job.Status == ScheduledJobStatus.Pending)
            .ToListAsync(cancellationToken);

        var missedIds = pending
            .Where(job => job.RunAt < cutoff)
            .Select(job => job.Id)
            .ToList();

        var missed = 0;

        if (missedIds.Count > 0)
        {
            missed = await _db.ScheduledJobs
                .Where(job => missedIds.Contains(job.Id))
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(job => job.Status, ScheduledJobStatus.Failed)
                        .SetProperty(job => job.LastError, "missed")
                        .SetProperty(job => job.UpdatedAt, now),
                    cancellationToken);
        }

        return reclaimed + missed;
    }

    private static string Truncate(string value, int maxLength)
        => value.Length <= maxLength ? value : value[..maxLength];
}
