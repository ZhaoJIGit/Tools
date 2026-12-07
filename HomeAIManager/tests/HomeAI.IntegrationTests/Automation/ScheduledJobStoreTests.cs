using HomeAI.Automation.Scheduling;
using HomeAI.Domain.Enums;
using HomeAI.Infrastructure.Persistence;
using HomeAI.Infrastructure.Scheduling;
using HomeAI.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace HomeAI.IntegrationTests.Automation;

public sealed class ScheduledJobStoreTests
{
    [Fact]
    public async Task Enqueues_and_claims_only_due_pending_jobs()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new FakeClock(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
        await using var database = new TempSqliteDatabase();
        await MigrateAsync(database, clock, ct);

        Guid dueId;

        await using (var db = database.CreateContext(clock))
        {
            var store = new EfScheduledJobStore(db, clock);
            dueId = await store.EnqueueAsync(Action(), clock.UtcNow.AddSeconds(-1), ct);
            await store.EnqueueAsync(Action(), clock.UtcNow.AddMinutes(5), ct);

            var claimed = await store.ClaimDueAsync(clock.UtcNow, 10, ct);
            Assert.Single(claimed);
            Assert.Equal(dueId, claimed[0].Id);
            Assert.Equal(ScheduledJobStatus.Claimed, claimed[0].Status);
            Assert.Equal(1, claimed[0].Attempts);

            var none = await store.ClaimDueAsync(clock.UtcNow, 10, ct);
            Assert.Empty(none);
        }

        await using (var db = database.CreateContext(clock))
        {
            var job = await db.ScheduledJobs.SingleAsync(item => item.Id == dueId, ct);
            Assert.Equal(ScheduledJobStatus.Claimed, job.Status);
            Assert.Equal(1, job.Attempts);
        }
    }

    [Fact]
    public async Task Mark_done_and_failed_update_status_and_error()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new FakeClock(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
        await using var database = new TempSqliteDatabase();
        await MigrateAsync(database, clock, ct);

        Guid doneId;
        Guid failedId;

        await using (var db = database.CreateContext(clock))
        {
            var store = new EfScheduledJobStore(db, clock);
            doneId = await store.EnqueueAsync(Action(), clock.UtcNow, ct);
            failedId = await store.EnqueueAsync(Action(), clock.UtcNow, ct);
            await store.ClaimDueAsync(clock.UtcNow, 10, ct);

            await store.MarkDoneAsync(doneId, clock.UtcNow, ct);
            await store.MarkFailedAsync(failedId, new string('x', 900), clock.UtcNow, ct);
        }

        await using (var db = database.CreateContext(clock))
        {
            var done = await db.ScheduledJobs.SingleAsync(item => item.Id == doneId, ct);
            var failed = await db.ScheduledJobs.SingleAsync(item => item.Id == failedId, ct);

            Assert.Equal(ScheduledJobStatus.Done, done.Status);
            Assert.Null(done.LastError);
            Assert.Equal(ScheduledJobStatus.Failed, failed.Status);
            Assert.Equal(500, failed.LastError!.Length);
        }
    }

    [Fact]
    public async Task Restart_recovery_resets_claimed_and_marks_missed_pending_failed()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new FakeClock(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
        await using var database = new TempSqliteDatabase();
        await MigrateAsync(database, clock, ct);

        Guid recentId;
        Guid staleId;

        await using (var db = database.CreateContext(clock))
        {
            var store = new EfScheduledJobStore(db, clock);
            recentId = await store.EnqueueAsync(Action(), clock.UtcNow.AddMinutes(-1), ct);
            staleId = await store.EnqueueAsync(Action(), clock.UtcNow.AddMinutes(-10), ct);

            var claimed = await store.ClaimDueAsync(clock.UtcNow, 10, ct);
            Assert.Equal(2, claimed.Count);
        }

        // 模拟进程重启：Claimed 应先回到 Pending，超过宽限期的任务直接失败。
        await using (var db = database.CreateContext(clock))
        {
            var store = new EfScheduledJobStore(db, clock);
            var recovered = await store.RecoverInterruptedAsync(clock.UtcNow, TimeSpan.FromMinutes(5), ct);
            Assert.Equal(3, recovered);
        }

        await using (var db = database.CreateContext(clock))
        {
            var store = new EfScheduledJobStore(db, clock);
            var recent = await db.ScheduledJobs.SingleAsync(item => item.Id == recentId, ct);
            var stale = await db.ScheduledJobs.SingleAsync(item => item.Id == staleId, ct);

            Assert.Equal(ScheduledJobStatus.Pending, recent.Status);
            Assert.Equal(ScheduledJobStatus.Failed, stale.Status);
            Assert.Equal("missed", stale.LastError);

            var claimed = await store.ClaimDueAsync(clock.UtcNow, 10, ct);
            Assert.Single(claimed);
            Assert.Equal(recentId, claimed[0].Id);
        }
    }

    [Fact]
    public async Task Cancel_is_idempotent_for_active_jobs()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new FakeClock(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
        await using var database = new TempSqliteDatabase();
        await MigrateAsync(database, clock, ct);

        Guid jobId;

        await using (var db = database.CreateContext(clock))
        {
            var store = new EfScheduledJobStore(db, clock);
            jobId = await store.EnqueueAsync(Action(), clock.UtcNow.AddMinutes(1), ct);
            await store.CancelAsync(jobId, ct);
            await store.CancelAsync(jobId, ct);
        }

        await using (var db = database.CreateContext(clock))
        {
            var job = await db.ScheduledJobs.SingleAsync(item => item.Id == jobId, ct);
            Assert.Equal(ScheduledJobStatus.Cancelled, job.Status);
            Assert.Empty(await new EfScheduledJobStore(db, clock)
                .ClaimDueAsync(clock.UtcNow.AddMinutes(5), 10, ct));
        }
    }

    private static ScheduledAction Action() => new(
        Guid.Parse("11111111-1111-1111-1111-111111111111"),
        JobSourceType.Automation,
        Guid.Parse("22222222-2222-2222-2222-222222222222"),
        "{\"nextActionIndex\":1}");

    private static async Task MigrateAsync(
        TempSqliteDatabase database,
        FakeClock clock,
        CancellationToken cancellationToken)
    {
        await using var db = database.CreateContext(clock);
        await db.Database.MigrateAsync(cancellationToken);
    }
}
