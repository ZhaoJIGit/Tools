using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using HomeAI.Devices.Abstractions;
using HomeAI.Devices.Models;
using HomeAI.Domain.Entities;
using HomeAI.Domain.Enums;
using HomeAI.Infrastructure.Persistence;
using HomeAI.Shared.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using DeviceStateModel = HomeAI.Devices.Models.DeviceState;

namespace HomeAI.Infrastructure.Persistence.Devices;

/// <summary>
/// 将适配器发现的设备幂等写入 Devices，并提供系统 DeviceId ↔ ExternalId 映射。
/// 当前按需同步（每个请求一次），后续可替换为发现托管服务。
/// </summary>
public sealed class DeviceCatalog : IDeviceCatalog
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> SyncGates = new();
    private static readonly ConcurrentDictionary<Guid, DateTimeOffset> LastSynced = new();
    private static readonly TimeSpan SyncFreshness = TimeSpan.FromSeconds(5);

    private readonly HomeAIDbContext _db;
    private readonly IDeviceAdapterRegistry _adapters;
    private readonly IDeviceStateStore _stateStore;
    private readonly IClock _clock;
    private readonly ILogger<DeviceCatalog> _logger;
    private bool _synced;

    public DeviceCatalog(
        HomeAIDbContext db,
        IDeviceAdapterRegistry adapters,
        IDeviceStateStore stateStore,
        IClock clock,
        ILogger<DeviceCatalog> logger)
    {
        _db = db;
        _adapters = adapters;
        _stateStore = stateStore;
        _clock = clock;
        _logger = logger;
    }

    public async Task<DeviceDescriptor?> FindAsync(
        Guid deviceId,
        CancellationToken cancellationToken = default)
    {
        var entity = await _db.Devices
            .AsNoTracking()
            .FirstOrDefaultAsync(device => device.Id == deviceId, cancellationToken);

        return entity is null ? null : Map(entity);
    }

    public async Task<IReadOnlyList<DeviceDescriptor>> ListAsync(
        Guid homeId,
        CancellationToken cancellationToken = default)
    {
        await SynchronizeAsync(homeId, cancellationToken);

        var entities = await _db.Devices
            .AsNoTracking()
            .Where(device => device.HomeId == homeId)
            .ToListAsync(cancellationToken);

        return entities.Select(Map).ToList();
    }

    public async Task SynchronizeAsync(Guid homeId, CancellationToken cancellationToken = default)
    {
        if (_synced)
        {
            return;
        }

        var gate = SyncGates.GetOrAdd(homeId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);

        try
        {
            var now = _clock.UtcNow;

            if (_synced
                || (LastSynced.TryGetValue(homeId, out var lastSynced)
                    && now - lastSynced < SyncFreshness))
            {
                _synced = true;
                return;
            }

            var rooms = await _db.Rooms
                .AsNoTracking()
                .Where(room => room.HomeId == homeId)
                .ToDictionaryAsync(room => room.Name, room => room.Id, cancellationToken);

            foreach (var adapter in _adapters.Adapters)
            {
                IReadOnlyList<DeviceDescriptor> discovered;

                try
                {
                    discovered = await adapter.DiscoverAsync(cancellationToken);
                }
                catch (Exception exception)
                {
                    _logger.LogWarning(exception, "设备发现失败 {AdapterKey}", adapter.AdapterKey);
                    continue;
                }

                foreach (var descriptor in discovered)
                {
                    await UpsertAsync(homeId, adapter.AdapterKey, descriptor, rooms, cancellationToken);
                }
            }

            await _db.SaveChangesAsync(cancellationToken);
            await RefreshStatesAsync(homeId, cancellationToken);
            LastSynced[homeId] = _clock.UtcNow;
            _synced = true;
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task UpsertAsync(
        Guid homeId,
        string adapterKey,
        DeviceDescriptor descriptor,
        IReadOnlyDictionary<string, Guid> rooms,
        CancellationToken cancellationToken)
    {
        var entity = await _db.Devices.FirstOrDefaultAsync(
            device => device.HomeId == homeId
                && device.AdapterKey == adapterKey
                && device.ExternalId == descriptor.ExternalId
                && !device.IsDeleted,
            cancellationToken);

        if (entity is null)
        {
            entity = new Device
            {
                HomeId = homeId,
                AdapterKey = adapterKey,
                ExternalId = descriptor.ExternalId
            };
            _db.Devices.Add(entity);
        }

        entity.Name = descriptor.Name;
        entity.DeviceType = descriptor.DeviceType;
        entity.Brand = descriptor.Brand;
        entity.Enabled = descriptor.Enabled;
        entity.CapabilitiesJson = JsonSerializer.Serialize(descriptor.Capabilities, JsonOptions);
        entity.AttributesJson = descriptor.Attributes is null
            ? null
            : JsonSerializer.Serialize(descriptor.Attributes, JsonOptions);
        entity.LastSeenAt = _clock.UtcNow;
        entity.Online = true;

        if (descriptor.Attributes is not null
            && descriptor.Attributes.TryGetValue("room", out var roomName)
            && rooms.TryGetValue(roomName, out var roomId))
        {
            entity.RoomId = roomId;
        }
    }

    private async Task RefreshStatesAsync(Guid homeId, CancellationToken cancellationToken)
    {
        var devices = await _db.Devices
            .AsNoTracking()
            .Where(device => device.HomeId == homeId && !device.IsDeleted)
            .ToListAsync(cancellationToken);

        foreach (var device in devices)
        {
            var adapter = _adapters.Find(device.AdapterKey);

            if (adapter is null)
            {
                continue;
            }

            try
            {
                var snapshot = await adapter.GetStateAsync(device.ExternalId, cancellationToken);
                _stateStore.Apply(new DeviceStateModel(
                    device.Id,
                    snapshot.Online,
                    snapshot.Values,
                    snapshot.LastUpdated,
                    "discovery"));
            }
            catch (Exception exception)
            {
                _logger.LogDebug(exception, "读取设备状态失败 {DeviceId}", device.Id);
            }
        }
    }

    private static DeviceDescriptor Map(Device entity)
    {
        var capabilities = string.IsNullOrWhiteSpace(entity.CapabilitiesJson)
            ? []
            : JsonSerializer.Deserialize<List<DeviceCapability>>(entity.CapabilitiesJson, JsonOptions) ?? [];

        var attributes = string.IsNullOrWhiteSpace(entity.AttributesJson)
            ? null
            : JsonSerializer.Deserialize<Dictionary<string, string>>(entity.AttributesJson, JsonOptions);

        return new DeviceDescriptor(
            entity.ExternalId,
            entity.Name,
            entity.DeviceType,
            entity.Brand,
            capabilities,
            attributes,
            entity.Id,
            entity.HomeId,
            entity.RoomId,
            entity.AdapterKey,
            entity.Enabled);
    }
}
