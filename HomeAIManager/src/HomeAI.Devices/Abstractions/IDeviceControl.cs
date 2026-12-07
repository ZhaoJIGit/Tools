using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;

namespace HomeAI.Devices.Abstractions;

public interface IDeviceCatalog
{
    Task<DeviceDescriptor?> FindAsync(Guid deviceId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DeviceDescriptor>> ListAsync(Guid homeId, CancellationToken cancellationToken = default);
}

public interface IDeviceStateStore
{
    DeviceState? Get(Guid deviceId);

    void Apply(DeviceState state);

    event EventHandler<DeviceStateChanged>? Changed;
}

public interface ICommandVerifier
{
    Task<VerificationResult> WaitAsync(
        Guid deviceId,
        Capability capability,
        object? expectedValue,
        TimeSpan timeout,
        CancellationToken cancellationToken = default);
}

public interface IDeviceControlHub
{
    Task<CommandResult> ExecuteAsync(
        DeviceCommand command,
        CommandContext context,
        CancellationToken cancellationToken = default);

    Task<PlanResult> ExecutePlanAsync(
        ExecutionPlan plan,
        CommandContext context,
        CancellationToken cancellationToken = default);
}

public interface IPlanValidator
{
    Task<PlanValidationResult> ValidateAsync(
        ExecutionPlan plan,
        CommandContext context,
        CancellationToken cancellationToken = default);
}

public interface IDeviceCommandAuditStore
{
    Task RecordAsync(
        DeviceCommandAuditRecord record,
        CancellationToken cancellationToken = default);
}
