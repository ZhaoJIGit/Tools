using HomeAI.Devices.Abstractions;
using HomeAI.HomeState.Abstractions;
using HomeAI.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HomeAI.Infrastructure.Persistence.HomeState;

internal static class HomeAggregationLoader
{
    public static async Task<HomeAggregationInput> LoadAsync(
        IServiceProvider services,
        IDeviceStateStore stateStore,
        Guid homeId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var db = services.GetRequiredService<HomeAIDbContext>();

        var home = await db.Homes
            .AsNoTracking()
            .Where(item => item.Id == homeId)
            .Select(item => new { item.TimeZone })
            .FirstOrDefaultAsync(cancellationToken);

        var roomEntities = await db.Rooms
            .AsNoTracking()
            .Where(room => room.HomeId == homeId)
            .OrderBy(room => room.SortOrder)
            .ToListAsync(cancellationToken);

        var catalog = services.GetRequiredService<IDeviceCatalog>();
        var descriptors = await catalog.ListAsync(homeId, cancellationToken);

        var rooms = roomEntities
            .Select(room => new AggregationRoom(room.Id, room.Name, room.SortOrder))
            .ToList();

        var devices = descriptors
            .Select(device => new AggregationDevice(
                device.Id,
                device.RoomId,
                device.Name,
                device.DeviceType,
                device.Enabled,
                stateStore.Get(device.Id)))
            .ToList();

        return new HomeAggregationInput(homeId, home?.TimeZone, now, rooms, devices);
    }
}
