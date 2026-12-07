using System.Text.Json;
using HomeAI.Devices.HomeAssistant.Mapping;
using HomeAI.Devices.HomeAssistant.Protocol;
using HomeAI.Domain.Enums;

namespace HomeAI.UnitTests.Devices;

public sealed class HaEntityMapperTests
{
    private readonly HaEntityMapper _mapper = new();

    [Fact]
    public void Light_maps_capabilities_and_state_values()
    {
        var state = State(
            "light.kitchen",
            "on",
            ("friendly_name", "厨房灯"),
            ("brightness", 128),
            ("color_temp_kelvin", 3000),
            ("supported_color_modes", new[] { "color_temp", "hs" }));

        Assert.True(_mapper.TryMap(state, out var descriptor));
        Assert.Equal(DeviceType.Light, descriptor.DeviceType);
        Assert.Equal("厨房灯", descriptor.Name);
        Assert.Equal("light.kitchen", descriptor.ExternalId);
        Assert.Contains(descriptor.Capabilities, x => x.Capability == Capability.Power);
        Assert.Contains(descriptor.Capabilities, x => x.Capability == Capability.Brightness);
        Assert.Contains(descriptor.Capabilities, x => x.Capability == Capability.ColorTemperature);
        Assert.Contains(descriptor.Capabilities, x => x.Capability == Capability.Color);

        Assert.True(_mapper.TryMapState(state, out var snapshot));
        Assert.True(snapshot.Online);
        Assert.Equal("on", snapshot.Values[Capability.Power]);
        Assert.Equal(50, snapshot.Values[Capability.Brightness]);
        Assert.Equal(3000, snapshot.Values[Capability.ColorTemperature]);
    }

    [Fact]
    public void Sensor_maps_by_device_class()
    {
        var state = State(
            "sensor.living_temperature",
            "23.5",
            ("device_class", "temperature"),
            ("unit_of_measurement", "°C"));

        Assert.True(_mapper.TryMap(state, out var descriptor));
        Assert.Equal(DeviceType.Sensor, descriptor.DeviceType);
        Assert.Contains(descriptor.Capabilities, x => x.Capability == Capability.Temperature);

        Assert.True(_mapper.TryMapState(state, out var snapshot));
        Assert.Equal(23.5, snapshot.Values[Capability.Temperature]);
    }

    [Fact]
    public void Binary_sensor_maps_door_state()
    {
        var state = State(
            "binary_sensor.front_door",
            "on",
            ("device_class", "door"));

        Assert.True(_mapper.TryMap(state, out _));
        Assert.True(_mapper.TryMapState(state, out var snapshot));
        Assert.Equal("open", snapshot.Values[Capability.DoorState]);
    }

    [Fact]
    public void Unavailable_entity_is_offline_without_values()
    {
        var state = State("light.kitchen", "unavailable", ("friendly_name", "厨房灯"));

        Assert.True(_mapper.TryMapState(state, out var snapshot));
        Assert.False(snapshot.Online);
        Assert.Empty(snapshot.Values);
    }

    [Fact]
    public void Unsupported_domain_is_skipped()
    {
        var state = State("automation.morning", "on");

        Assert.False(_mapper.TryMap(state, out _));
        Assert.False(_mapper.TryMapState(state, out _));
    }

    private static HaStateDto State(
        string entityId,
        string state,
        params (string Key, object? Value)[] attributes)
    {
        return new HaStateDto(
            entityId,
            state,
            Attributes(attributes),
            LastChanged: null,
            LastUpdated: new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
    }

    private static Dictionary<string, JsonElement> Attributes(
        (string Key, object? Value)[] items)
        => items.ToDictionary(x => x.Key, x => JsonSerializer.SerializeToElement(x.Value));
}
