using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;
using HomeAI.HomeState.Abstractions;
using HomeAI.TestSupport;

namespace HomeAI.UnitTests.HomeState;

public sealed class HomeSnapshotCalculatorTests
{
    private static readonly DateTimeOffset Night = new(2026, 1, 1, 23, 30, 0, TimeSpan.Zero);

    [Fact]
    public void Aggregates_rooms_presence_lock_gas_and_lights()
    {
        var living = new AggregationRoom(Guid.NewGuid(), "客厅", 1);
        var bedroom = new AggregationRoom(Guid.NewGuid(), "主卧", 2);

        var devices = new List<AggregationDevice>
        {
            Device("客厅主灯", DeviceType.Light, living.Id, true, (Capability.Power, "on")),
            Device("客厅氛围灯", DeviceType.Light, living.Id, true, (Capability.Power, "off")),
            Device("主卧主灯", DeviceType.Light, bedroom.Id, true, (Capability.Power, "on")),
            Device("客厅雷达", DeviceType.Radar, living.Id, true, (Capability.Presence, true)),
            Device("主卧雷达", DeviceType.Radar, bedroom.Id, true, (Capability.Presence, false)),
            Device("客厅温湿度", DeviceType.Sensor, living.Id, true,
                (Capability.Temperature, 23.5), (Capability.Humidity, 45.0), (Capability.Illuminance, 120.0)),
            Device("门锁", DeviceType.Lock, living.Id, true, (Capability.LockState, "locked")),
            Device("厨房燃气", DeviceType.Sensor, null, true, (Capability.Alarm, "none"))
        };

        var input = new HomeAggregationInput(Guid.NewGuid(), "UTC", Night, [living, bedroom], devices);
        var snapshot = HomeSnapshotCalculator.Calculate(input);

        Assert.Equal(OccupancyState.Occupied, snapshot.Occupancy);
        Assert.True(snapshot.IsNight);
        Assert.Equal(HomeLockState.Locked, snapshot.FrontDoorLock);
        Assert.Equal(HomeGasState.Normal, snapshot.Gas);
        Assert.Equal(2, snapshot.LightsOn);
        Assert.Equal(3, snapshot.LightsTotal);
        Assert.Equal(8, snapshot.DevicesOnline);
        Assert.Equal(8, snapshot.DevicesTotal);

        var livingSnapshot = snapshot.Rooms.Single(room => room.Id == living.Id);
        Assert.Equal(OccupancyState.Occupied, livingSnapshot.Occupancy);
        Assert.Equal(1, livingSnapshot.LightsOn);
        Assert.Equal(2, livingSnapshot.LightsTotal);
        Assert.Equal(23.5, livingSnapshot.Temperature);
        Assert.Equal(45, livingSnapshot.Humidity);
        Assert.Equal(120, livingSnapshot.Illuminance);

        var bedroomSnapshot = snapshot.Rooms.Single(room => room.Id == bedroom.Id);
        Assert.Equal(OccupancyState.Empty, bedroomSnapshot.Occupancy);
    }

    [Fact]
    public void Missing_state_is_unknown_not_default()
    {
        var room = new AggregationRoom(Guid.NewGuid(), "次卧", 1);
        var devices = new List<AggregationDevice>
        {
            new(Guid.NewGuid(), room.Id, "离线雷达", DeviceType.Radar, true, null),
            new(Guid.NewGuid(), room.Id, "离线门锁", DeviceType.Lock, true, null),
            new(Guid.NewGuid(), room.Id, "离线燃气", DeviceType.Sensor, true, null),
            new(Guid.NewGuid(), room.Id, "离线灯", DeviceType.Light, true, null)
        };

        var input = new HomeAggregationInput(Guid.NewGuid(), "UTC", Night, [room], devices);
        var snapshot = HomeSnapshotCalculator.Calculate(input);

        Assert.Equal(OccupancyState.Unknown, snapshot.Occupancy);
        Assert.Equal(HomeLockState.Unknown, snapshot.FrontDoorLock);
        Assert.Equal(HomeGasState.Unknown, snapshot.Gas);
        Assert.Equal(0, snapshot.LightsOn);
        Assert.Equal(1, snapshot.LightsTotal);
        Assert.Equal(0, snapshot.DevicesOnline);

        var roomSnapshot = Assert.Single(snapshot.Rooms);
        Assert.Equal(OccupancyState.Unknown, roomSnapshot.Occupancy);
        Assert.Null(roomSnapshot.Temperature);
        Assert.Null(roomSnapshot.Humidity);
        Assert.Null(roomSnapshot.Illuminance);
    }

    [Fact]
    public void Offline_sensors_are_ignored()
    {
        var room = new AggregationRoom(Guid.NewGuid(), "客厅", 1);
        var devices = new List<AggregationDevice>
        {
            Device("客厅雷达", DeviceType.Radar, room.Id, false, (Capability.Presence, true)),
            Device("门锁", DeviceType.Lock, room.Id, false, (Capability.LockState, "unlocked")),
            Device("厨房燃气", DeviceType.Sensor, null, false, (Capability.Alarm, "alert"))
        };

        var input = new HomeAggregationInput(Guid.NewGuid(), "UTC", Night, [room], devices);
        var snapshot = HomeSnapshotCalculator.Calculate(input);

        Assert.Equal(OccupancyState.Unknown, snapshot.Occupancy);
        Assert.Equal(HomeLockState.Unknown, snapshot.FrontDoorLock);
        Assert.Equal(HomeGasState.Unknown, snapshot.Gas);
    }

    [Fact]
    public void Gas_alert_is_detected()
    {
        var devices = new List<AggregationDevice>
        {
            Device("厨房燃气", DeviceType.Sensor, null, true, (Capability.Alarm, "detected"))
        };

        var input = new HomeAggregationInput(Guid.NewGuid(), "UTC", Night, [], devices);
        var snapshot = HomeSnapshotCalculator.Calculate(input);

        Assert.Equal(HomeGasState.Alert, snapshot.Gas);
    }

    [Fact]
    public void Environment_filters_room_and_keeps_outdoor_sensor()
    {
        var living = new AggregationRoom(Guid.NewGuid(), "客厅", 1);
        var bedroom = new AggregationRoom(Guid.NewGuid(), "主卧", 2);

        var devices = new List<AggregationDevice>
        {
            Device("客厅温湿度", DeviceType.Sensor, living.Id, true,
                (Capability.Temperature, 24.0), (Capability.Humidity, 50.0), (Capability.Illuminance, 80.0)),
            Device("主卧温湿度", DeviceType.Sensor, bedroom.Id, true,
                (Capability.Temperature, 26.0), (Capability.Humidity, 55.0), (Capability.Illuminance, 20.0)),
            Device("室外温度", DeviceType.Sensor, null, true, (Capability.Temperature, 12.0))
        };

        var input = new HomeAggregationInput(Guid.NewGuid(), "UTC", Night, [living, bedroom], devices);
        var environment = HomeSnapshotCalculator.CalculateEnvironment(input, living.Id);

        Assert.Equal(24.0, environment.IndoorTemperature);
        Assert.Equal(50.0, environment.IndoorHumidity);
        Assert.Equal(80.0, environment.Illuminance);
        Assert.Equal(12.0, environment.OutdoorTemperature);
        Assert.Single(environment.Rooms);
        Assert.Equal("客厅", environment.Rooms[0].RoomName);
    }

    [Fact]
    public void Ttl_cache_expires_after_two_seconds()
    {
        var clock = new FakeClock();
        var cache = new TtlCache<string, int>();

        cache.Set("home", 1, clock.UtcNow, TimeSpan.FromSeconds(2));

        clock.AdvanceSeconds(1.999);
        Assert.True(cache.TryGet("home", clock.UtcNow, out var value));
        Assert.Equal(1, value);

        clock.AdvanceSeconds(0.001);
        Assert.False(cache.TryGet("home", clock.UtcNow, out _));
    }

    private static AggregationDevice Device(
        string name,
        DeviceType type,
        Guid? roomId,
        bool online,
        params (Capability Capability, object? Value)[] values)
        => new(
            Guid.NewGuid(),
            roomId,
            name,
            type,
            true,
            new DeviceState(
                Guid.NewGuid(),
                online,
                values.ToDictionary(item => item.Capability, item => item.Value),
                Night,
                "test"));
}
