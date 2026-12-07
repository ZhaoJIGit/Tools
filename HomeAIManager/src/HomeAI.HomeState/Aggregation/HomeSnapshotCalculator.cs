using System.Globalization;
using System.Text.Json;
using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;

namespace HomeAI.HomeState.Abstractions;

/// <summary>
/// 纯函数聚合器：不读时钟、不做 I/O。状态缺失返回 Unknown/null，不填默认值。
/// </summary>
public static class HomeSnapshotCalculator
{
    private static readonly string[] ActiveAlarmValues =
    [
        "alert",
        "detected",
        "on",
        "true",
        "1",
        "leak",
        "gas",
        "triggered"
    ];

    public static HomeSnapshot Calculate(HomeAggregationInput input)
    {
        var devices = input.Devices.Where(device => device.Enabled).ToList();

        var rooms = input.Rooms
            .OrderBy(room => room.SortOrder)
            .Select(room => CalculateRoom(room, devices))
            .ToList();

        return new HomeSnapshot(
            input.HomeId,
            CalculateOccupancy(devices),
            IsNight(input.TimeZone, input.NowUtc),
            CalculateLock(devices),
            CalculateGas(devices),
            devices.Count(IsLightOn),
            devices.Count(device => device.DeviceType == DeviceType.Light),
            devices.Count(device => device.State?.Online == true),
            devices.Count,
            rooms,
            input.NowUtc,
            FromCache: false);
    }

    public static EnvironmentSnapshot CalculateEnvironment(HomeAggregationInput input, Guid? roomId)
    {
        var devices = input.Devices.Where(device => device.Enabled).ToList();
        var selectedRooms = roomId is { } id
            ? input.Rooms.Where(room => room.Id == id).ToList()
            : input.Rooms.OrderBy(room => room.SortOrder).ToList();

        var roomEnvironments = selectedRooms
            .Select(room =>
            {
                var roomDevices = devices.Where(device => device.RoomId == room.Id).ToList();

                return new RoomEnvironment(
                    room.Id,
                    room.Name,
                    FirstDouble(roomDevices, Capability.Temperature),
                    FirstDouble(roomDevices, Capability.Humidity),
                    FirstDouble(roomDevices, Capability.Illuminance));
            })
            .ToList();

        var outdoor = devices
            .Where(device => device.Name.Contains("室外", StringComparison.OrdinalIgnoreCase)
                || device.Name.Contains("户外", StringComparison.OrdinalIgnoreCase))
            .Select(device => TryDouble(device.State, Capability.Temperature, out var value) ? value : (double?)null)
            .FirstOrDefault(value => value is not null);

        return new EnvironmentSnapshot(
            roomEnvironments.Select(room => room.Temperature).FirstOrDefault(value => value is not null),
            roomEnvironments.Select(room => room.Humidity).FirstOrDefault(value => value is not null),
            outdoor,
            roomEnvironments.Select(room => room.Illuminance).FirstOrDefault(value => value is not null),
            roomEnvironments);
    }

    private static RoomSnapshot CalculateRoom(AggregationRoom room, IReadOnlyList<AggregationDevice> devices)
    {
        var roomDevices = devices.Where(device => device.RoomId == room.Id).ToList();

        return new RoomSnapshot(
            room.Id,
            room.Name,
            CalculateOccupancy(roomDevices),
            roomDevices.Count(IsLightOn),
            roomDevices.Count(device => device.DeviceType == DeviceType.Light),
            roomDevices.Count(device => device.State?.Online == true),
            roomDevices.Count,
            FirstDouble(roomDevices, Capability.Temperature),
            FirstDouble(roomDevices, Capability.Humidity),
            FirstDouble(roomDevices, Capability.Illuminance));
    }

    private static OccupancyState CalculateOccupancy(IReadOnlyList<AggregationDevice> devices)
    {
        var radars = devices
            .Where(device => device.DeviceType == DeviceType.Radar)
            .Where(device => TryBool(device.State, Capability.Presence, out _))
            .ToList();

        if (radars.Count == 0)
        {
            return OccupancyState.Unknown;
        }

        return radars.Any(device => TryBool(device.State, Capability.Presence, out var occupied) && occupied)
            ? OccupancyState.Occupied
            : OccupancyState.Empty;
    }

    private static HomeLockState CalculateLock(IReadOnlyList<AggregationDevice> devices)
    {
        var locks = devices
            .Where(device => device.DeviceType == DeviceType.Lock)
            .Where(device => TryString(device.State, Capability.LockState, out _))
            .ToList();

        if (locks.Count == 0)
        {
            return HomeLockState.Unknown;
        }

        return locks.Any(device =>
            TryString(device.State, Capability.LockState, out var value)
            && value.Equals("unlocked", StringComparison.OrdinalIgnoreCase))
            ? HomeLockState.Unlocked
            : HomeLockState.Locked;
    }

    private static HomeGasState CalculateGas(IReadOnlyList<AggregationDevice> devices)
    {
        var gasSensors = devices
            .Where(device => device.DeviceType == DeviceType.Sensor)
            .Where(device => device.Name.Contains("燃气", StringComparison.OrdinalIgnoreCase))
            .Where(device => TryString(device.State, Capability.Alarm, out _))
            .ToList();

        if (gasSensors.Count == 0)
        {
            return HomeGasState.Unknown;
        }

        return gasSensors.Any(device =>
            TryString(device.State, Capability.Alarm, out var value)
            && ActiveAlarmValues.Contains(value, StringComparer.OrdinalIgnoreCase))
            ? HomeGasState.Alert
            : HomeGasState.Normal;
    }

    private static bool IsLightOn(AggregationDevice device)
        => device.DeviceType == DeviceType.Light
            && TryString(device.State, Capability.Power, out var value)
            && value.Equals("on", StringComparison.OrdinalIgnoreCase);

    private static double? FirstDouble(IReadOnlyList<AggregationDevice> devices, Capability capability)
    {
        foreach (var device in devices)
        {
            if (TryDouble(device.State, capability, out var value))
            {
                return value;
            }
        }

        return null;
    }

    private static bool TryBool(DeviceState? state, Capability capability, out bool value)
    {
        value = false;

        if (state is not { Online: true } || !state.Values.TryGetValue(capability, out var raw) || raw is null)
        {
            return false;
        }

        if (raw is bool flag)
        {
            value = flag;
            return true;
        }

        if (raw is JsonElement element)
        {
            if (element.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                value = element.GetBoolean();
                return true;
            }

            return element.ValueKind == JsonValueKind.String
                && bool.TryParse(element.GetString(), out value);
        }

        return bool.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), out value);
    }

    private static bool TryDouble(DeviceState? state, Capability capability, out double value)
    {
        value = 0;

        if (state is not { Online: true } || !state.Values.TryGetValue(capability, out var raw) || raw is null)
        {
            return false;
        }

        if (raw is JsonElement element)
        {
            return element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out value);
        }

        return double.TryParse(
            Convert.ToString(raw, CultureInfo.InvariantCulture),
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out value);
    }

    private static bool TryString(DeviceState? state, Capability capability, out string value)
    {
        value = string.Empty;

        if (state is not { Online: true } || !state.Values.TryGetValue(capability, out var raw) || raw is null)
        {
            return false;
        }

        value = raw is JsonElement element
            ? element.ToString()
            : Convert.ToString(raw, CultureInfo.InvariantCulture) ?? string.Empty;
        value = value.Trim();

        return value.Length > 0;
    }

    private static bool IsNight(string? timeZoneId, DateTimeOffset nowUtc)
    {
        var local = nowUtc;

        if (!string.IsNullOrWhiteSpace(timeZoneId))
        {
            try
            {
                local = TimeZoneInfo.ConvertTime(nowUtc, TimeZoneInfo.FindSystemTimeZoneById(timeZoneId));
            }
            catch (TimeZoneNotFoundException)
            {
            }
            catch (InvalidTimeZoneException)
            {
            }
        }

        return local.Hour is >= 23 or < 6;
    }
}
