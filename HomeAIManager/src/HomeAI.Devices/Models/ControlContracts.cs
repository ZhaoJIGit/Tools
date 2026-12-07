using HomeAI.Domain.Enums;

namespace HomeAI.Devices.Models;

public sealed record DeviceCommand(
    Guid DeviceId,
    Capability Capability,
    string Action,
    IReadOnlyDictionary<string, object?> Parameters);

public sealed record CommandContext(
    ActorType Actor,
    string? ActorId = null,
    Guid? CommandId = null,
    string? CorrelationId = null,
    bool UserConfirmed = false,
    bool IsNight = false,
    bool IsAway = false);

public sealed record CommandResult(
    CommandStatus Status,
    Guid DeviceId,
    Capability Capability,
    string Action,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    IReadOnlyDictionary<Capability, object?>? ObservedValues = null,
    bool IdempotentHit = false,
    int DurationMs = 0)
{
    public bool IsSuccess => Status == CommandStatus.Succeeded;
}

public sealed record DeviceState(
    Guid DeviceId,
    bool Online,
    IReadOnlyDictionary<Capability, object?> Values,
    DateTimeOffset? LastUpdated,
    string Source,
    bool Stale = false);

public sealed record DeviceStateChanged(
    Guid DeviceId,
    DeviceState State,
    DeviceState? Previous);

public sealed record VerificationResult(
    bool Matched,
    object? ObservedValue,
    DeviceState? State);

public sealed record ExecutionPlan(IReadOnlyList<PlanStep> Steps);

public sealed record PlanStep(
    int Order,
    Guid DeviceId,
    Capability Capability,
    string Action,
    IReadOnlyDictionary<string, object?> Parameters,
    bool ContinueOnError = true);

public sealed record PlanValidationError(int StepIndex, string Code, string Message);

public sealed record PlanValidationResult(bool IsValid, IReadOnlyList<PlanValidationError> Errors)
{
    public static PlanValidationResult Ok() => new(true, []);

    public static PlanValidationResult Fail(params PlanValidationError[] errors) => new(false, errors);
}

public sealed record PlanStepResult(int Index, Guid DeviceId, CommandResult Result);

public sealed record PlanResult(
    bool Success,
    IReadOnlyList<PlanStepResult> Steps,
    IReadOnlyList<PlanValidationError>? ValidationErrors = null);

public sealed record DeviceCommandAuditRecord(
    Guid HomeId,
    Guid DeviceId,
    Guid CommandId,
    string Capability,
    string Action,
    string ParametersJson,
    ActorType ActorType,
    string? ActorId,
    CommandStatus Status,
    string? ErrorCode,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    int DurationMs,
    string? CorrelationId);
