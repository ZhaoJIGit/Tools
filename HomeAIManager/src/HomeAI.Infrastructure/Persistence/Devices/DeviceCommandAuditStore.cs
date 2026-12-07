using HomeAI.Devices.Abstractions;
using HomeAI.Devices.Models;
using HomeAI.Domain.Entities;
using HomeAI.Infrastructure.Persistence;

namespace HomeAI.Infrastructure.Persistence.Devices;

public sealed class DeviceCommandAuditStore : IDeviceCommandAuditStore
{
    private readonly HomeAIDbContext _db;

    public DeviceCommandAuditStore(HomeAIDbContext db)
    {
        _db = db;
    }

    public async Task RecordAsync(
        DeviceCommandAuditRecord record,
        CancellationToken cancellationToken = default)
    {
        _db.DeviceCommandAudits.Add(new DeviceCommandAudit
        {
            HomeId = record.HomeId,
            DeviceId = record.DeviceId,
            CommandId = record.CommandId,
            Capability = record.Capability,
            Action = record.Action,
            ParametersJson = record.ParametersJson,
            ActorType = record.ActorType,
            ActorId = record.ActorId,
            Status = record.Status,
            ErrorCode = record.ErrorCode,
            StartedAt = record.StartedAt,
            FinishedAt = record.FinishedAt,
            DurationMs = record.DurationMs,
            CorrelationId = record.CorrelationId
        });

        await _db.SaveChangesAsync(cancellationToken);
    }
}
