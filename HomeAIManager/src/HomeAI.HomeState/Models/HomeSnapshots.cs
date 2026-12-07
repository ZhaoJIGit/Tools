using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;

namespace HomeAI.HomeState.Abstractions;

public enum OccupancyState
{
    Unknown,
    Occupied,
    Empty
}

public enum HomeLockState
{
    Unknown,
    Locked,
    Unlocked
}

public enum HomeGasState
{
    Unknown,
    Normal,
    Alert
}

public sealed record RoomSnapshot(
    Guid Id,
    string Name,
    OccupancyState Occupancy,
    int LightsOn,
    int LightsTotal,
    int DevicesOnline,
    int DevicesTotal,
    double? Temperature,
    double? Humidity,
    double? Illuminance);

public sealed record HomeSnapshot(
    Guid HomeId,
    OccupancyState Occupancy,
    bool IsNight,
    HomeLockState FrontDoorLock,
    HomeGasState Gas,
    int LightsOn,
    int LightsTotal,
    int DevicesOnline,
    int DevicesTotal,
    IReadOnlyList<RoomSnapshot> Rooms,
    DateTimeOffset GeneratedAt,
    bool FromCache);

public sealed record RoomEnvironment(
    Guid RoomId,
    string RoomName,
    double? Temperature,
    double? Humidity,
    double? Illuminance);

public sealed record EnvironmentSnapshot(
    double? IndoorTemperature,
    double? IndoorHumidity,
    double? OutdoorTemperature,
    double? Illuminance,
    IReadOnlyList<RoomEnvironment> Rooms);
