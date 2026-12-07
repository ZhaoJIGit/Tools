using HomeAI.Domain.Enums;

namespace HomeAI.Domain.Entities;

public sealed class Automation : VersionedEntity
{
    public Guid HomeId { get; set; }

    public Home? Home { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public bool Enabled { get; set; } = true;

    public int Priority { get; set; } = 50;

    public ConflictPolicy ConflictPolicy { get; set; } = ConflictPolicy.Skip;

    public string TriggerJson { get; set; } = "{}";

    public string? ConditionsJson { get; set; }

    public string ActionsJson { get; set; } = "[]";

    public bool ContinueOnError { get; set; }

    public int CooldownSeconds { get; set; }

    public int? MaxRunsPerHour { get; set; }

    public bool IsDeleted { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public ICollection<AutomationRun> Runs { get; set; } = new List<AutomationRun>();
}

public sealed class AutomationRun : EntityBase
{
    public Guid AutomationId { get; set; }

    public Automation? Automation { get; set; }

    public DateTimeOffset TriggeredAt { get; set; }

    public DateTimeOffset? FinishedAt { get; set; }

    public AutomationRunStatus Status { get; set; } = AutomationRunStatus.Running;

    public string? TriggerSnapshotJson { get; set; }

    public string? ConditionResultJson { get; set; }

    public string? ActionResultJson { get; set; }

    public string? SkipReason { get; set; }

    public string? CorrelationId { get; set; }

    public int? DurationMs { get; set; }
}

public sealed class ScheduledJob : AuditableEntity
{
    public Guid HomeId { get; set; }

    public JobSourceType SourceType { get; set; }

    public Guid SourceId { get; set; }

    public DateTimeOffset RunAt { get; set; }

    public string PayloadJson { get; set; } = "{}";

    public ScheduledJobStatus Status { get; set; } = ScheduledJobStatus.Pending;

    public int Attempts { get; set; }

    public string? LastError { get; set; }
}
