using HomeAI.Devices.Abstractions;
using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;

namespace HomeAI.Devices.Query;

public sealed class DeviceQueryService : IDeviceQueryService
{
    private const int MaxLimit = 200;

    private readonly IDeviceCatalog _catalog;
    private readonly IDeviceStateStore _stateStore;

    public DeviceQueryService(IDeviceCatalog catalog, IDeviceStateStore stateStore)
    {
        _catalog = catalog;
        _stateStore = stateStore;
    }

    public async Task<IReadOnlyList<DeviceSummary>> ListAsync(
        Guid homeId,
        Guid? roomId,
        DeviceType? deviceType,
        bool onlineOnly,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var devices = await _catalog.ListAsync(homeId, cancellationToken);
        var effectiveLimit = Math.Clamp(limit, 1, MaxLimit);

        return devices
            .Where(device => roomId is null || device.RoomId == roomId)
            .Where(device => deviceType is null || device.DeviceType == deviceType)
            .Select(ToSummary)
            .Where(device => !onlineOnly || device.Online)
            .Take(effectiveLimit)
            .ToList();
    }

    public async Task<DeviceSummary?> FindAsync(
        Guid homeId,
        string deviceReference,
        CancellationToken cancellationToken = default)
    {
        var devices = await _catalog.ListAsync(homeId, cancellationToken);
        var reference = deviceReference.Trim();

        if (Guid.TryParse(reference, out var id))
        {
            var byId = devices.FirstOrDefault(device => device.Id == id);
            return byId is null ? null : ToSummary(byId);
        }

        var exact = devices
            .Where(device => string.Equals(device.Name, reference, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (exact.Count == 1)
        {
            return ToSummary(exact[0]);
        }

        var fuzzy = devices
            .Where(device => device.Name.Contains(reference, StringComparison.OrdinalIgnoreCase))
            .ToList();

        return fuzzy.Count == 1 ? ToSummary(fuzzy[0]) : null;
    }

    private DeviceSummary ToSummary(DeviceDescriptor device)
    {
        var state = _stateStore.Get(device.Id);

        return new DeviceSummary(
            device.Id,
            device.Name,
            device.DeviceType,
            device.RoomId,
            state?.Online ?? false,
            device.Capabilities.Select(capability => capability.Capability).ToList(),
            state?.Values ?? new Dictionary<Capability, object?>(),
            device.AdapterKey,
            device.ExternalId);
    }
}
