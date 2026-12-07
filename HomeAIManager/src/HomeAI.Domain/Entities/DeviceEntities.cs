using HomeAI.Domain.Enums;

namespace HomeAI.Domain.Entities;

public sealed class Device : VersionedEntity
{
    public Guid HomeId { get; set; }

    public Home? Home { get; set; }

    public Guid? RoomId { get; set; }

    public Room? Room { get; set; }

    public string Name { get; set; } = string.Empty;

    public DeviceType DeviceType { get; set; }

    public string? Brand { get; set; }

    /// <summary>适配器标识：virtual / homeassistant。</summary>
    public string AdapterKey { get; set; } = string.Empty;

    /// <summary>适配器内标识：虚拟 ID 或 HA entity_id。</summary>
    public string ExternalId { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;

    public bool Online { get; set; }

    public string CapabilitiesJson { get; set; } = "[]";

    public string? AttributesJson { get; set; }

    public DateTimeOffset? LastSeenAt { get; set; }

    public bool IsDeleted { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public DeviceState? State { get; set; }

    public ICollection<DeviceCommandAudit> CommandAudits { get; set; } = new List<DeviceCommandAudit>();
}

/// <summary>
/// 设备状态快照。DeviceId 既是主键也是外键；运行时权威状态在内存中，此表用于恢复与审计。
/// </summary>
public sealed class DeviceState
{
    public Guid DeviceId { get; set; }

    public Device? Device { get; set; }

    public bool Online { get; set; }

    public string StateJson { get; set; } = "{}";

    public string Source { get; set; } = "unknown";

    public DateTimeOffset UpdatedAt { get; set; }

    public int Version { get; set; }
}

public sealed class DeviceCommandAudit : EntityBase
{
    public Guid HomeId { get; set; }

    public Guid DeviceId { get; set; }

    public Device? Device { get; set; }

    public Guid CommandId { get; set; }

    public string Capability { get; set; } = string.Empty;

    public string Action { get; set; } = string.Empty;

    public string ParametersJson { get; set; } = "{}";

    public ActorType ActorType { get; set; }

    public string? ActorId { get; set; }

    public CommandStatus Status { get; set; }

    public string? ErrorCode { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset? FinishedAt { get; set; }

    public int DurationMs { get; set; }

    public string? CorrelationId { get; set; }
}
