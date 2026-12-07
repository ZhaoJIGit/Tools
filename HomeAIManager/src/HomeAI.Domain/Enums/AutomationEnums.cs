namespace HomeAI.Domain.Enums;

public enum ActorType
{
    Ai,
    User,
    Automation,
    Scene,
    System
}

public enum AutomationRunStatus
{
    Running,
    Succeeded,
    PartiallyFailed,
    Failed,
    Skipped
}

public enum ConflictPolicy
{
    Skip,
    Override,
    Queue
}

public enum JobSourceType
{
    Automation,
    Scene
}

public enum ScheduledJobStatus
{
    Pending,
    Claimed,
    Done,
    Failed,
    Cancelled
}
