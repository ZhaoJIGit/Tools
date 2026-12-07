using HomeAI.Domain.Enums;

namespace HomeAI.Automation.Scheduling;

/// <summary>待持久化的延时动作；RunAt 统一使用 UTC。</summary>
public sealed record ScheduledAction(
    Guid HomeId,
    JobSourceType SourceType,
    Guid SourceId,
    string PayloadJson);

public sealed record ScheduledJobDescriptor(
    Guid Id,
    Guid HomeId,
    JobSourceType SourceType,
    Guid SourceId,
    DateTimeOffset RunAt,
    string PayloadJson,
    ScheduledJobStatus Status,
    int Attempts,
    string? LastError,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public interface IScheduler
{
    Task<Guid> ScheduleAsync(
        ScheduledAction action,
        DateTimeOffset runAt,
        CancellationToken cancellationToken = default);

    Task CancelAsync(Guid jobId, CancellationToken cancellationToken = default);
}

public interface IScheduledJobStore
{
    Task<Guid> EnqueueAsync(
        ScheduledAction action,
        DateTimeOffset runAt,
        CancellationToken cancellationToken = default);

    /// <summary>原子领取已到期任务（Pending → Claimed）。</summary>
    Task<IReadOnlyList<ScheduledJobDescriptor>> ClaimDueAsync(
        DateTimeOffset now,
        int limit,
        CancellationToken cancellationToken = default);

    Task MarkDoneAsync(Guid jobId, DateTimeOffset now, CancellationToken cancellationToken = default);

    Task MarkFailedAsync(
        Guid jobId,
        string error,
        DateTimeOffset now,
        CancellationToken cancellationToken = default);

    Task CancelAsync(Guid jobId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 启动恢复：Claimed → Pending；超过 missedGrace 仍未执行的 Pending → Failed(missed)。
    /// 返回恢复/标记失败的任务数。
    /// </summary>
    Task<int> RecoverInterruptedAsync(
        DateTimeOffset now,
        TimeSpan missedGrace,
        CancellationToken cancellationToken = default);
}

/// <summary>按 SourceType 处理到期任务；处理器在独立作用域内解析。</summary>
public interface IScheduledJobHandler
{
    JobSourceType SourceType { get; }

    Task HandleAsync(ScheduledJobDescriptor job, CancellationToken cancellationToken = default);
}
