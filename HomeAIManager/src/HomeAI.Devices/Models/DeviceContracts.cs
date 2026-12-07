using HomeAI.Domain.Enums;

namespace HomeAI.Devices.Models;

public enum CapabilityValueKind
{
    Boolean,
    Integer,
    Number,
    String,
    Object
}

public sealed record DeviceCapability(
    Capability Capability,
    bool Writable,
    CapabilityValueKind ValueKind,
    double? Min = null,
    double? Max = null,
    string? Unit = null,
    IReadOnlyList<string>? AllowedValues = null);

/// <summary>
/// 适配器发现的设备描述。ExternalId 由适配器解释（HA 为 entity_id），业务层只使用系统 DeviceId。
/// </summary>
public sealed record DeviceDescriptor(
    string ExternalId,
    string Name,
    DeviceType DeviceType,
    string? Brand,
    IReadOnlyList<DeviceCapability> Capabilities,
    IReadOnlyDictionary<string, string>? Attributes = null,
    Guid Id = default,
    Guid HomeId = default,
    Guid? RoomId = null,
    string AdapterKey = "",
    bool Enabled = true);

public sealed record AdapterStateSnapshot(
    string ExternalId,
    bool Online,
    IReadOnlyDictionary<Capability, object?> Values,
    DateTimeOffset? LastUpdated,
    string? RawState = null);

public sealed record AdapterCommand(
    string ExternalId,
    Guid CommandId,
    Capability Capability,
    string Action,
    IReadOnlyDictionary<string, object?> Parameters);

public sealed record AdapterCommandResult(
    bool Success,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    bool Retryable = false)
{
    public static AdapterCommandResult Ok() => new(true);

    public static AdapterCommandResult Fail(string errorCode, string errorMessage, bool retryable = false)
        => new(false, errorCode, errorMessage, retryable);
}

public sealed record AdapterEvent(string ExternalId, AdapterStateSnapshot Snapshot);

public enum AdapterHealthStatus
{
    Unknown,
    Healthy,
    Degraded,
    Unavailable,
    NotConfigured
}

public sealed record AdapterHealth(
    string AdapterKey,
    AdapterHealthStatus Status,
    string? Message,
    DateTimeOffset CheckedAt)
{
    public static AdapterHealth Healthy(string adapterKey, string? message = null, DateTimeOffset? checkedAt = null)
        => new(adapterKey, AdapterHealthStatus.Healthy, message, checkedAt ?? DateTimeOffset.UtcNow);

    public static AdapterHealth Degraded(string adapterKey, string message, DateTimeOffset? checkedAt = null)
        => new(adapterKey, AdapterHealthStatus.Degraded, message, checkedAt ?? DateTimeOffset.UtcNow);

    public static AdapterHealth Unavailable(string adapterKey, string message, DateTimeOffset? checkedAt = null)
        => new(adapterKey, AdapterHealthStatus.Unavailable, message, checkedAt ?? DateTimeOffset.UtcNow);

    public static AdapterHealth NotConfigured(string adapterKey, string message, DateTimeOffset? checkedAt = null)
        => new(adapterKey, AdapterHealthStatus.NotConfigured, message, checkedAt ?? DateTimeOffset.UtcNow);
}
