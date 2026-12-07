using System.Text.Json;
using HomeAI.Devices.HomeAssistant.Mapping;
using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;

namespace HomeAI.UnitTests.Devices;

public sealed class HaCommandMapperTests
{
    private readonly HaCommandMapper _mapper = new();

    [Fact]
    public void Brightness_maps_to_light_turn_on_with_percentage()
    {
        var command = Command("light.kitchen", Capability.Brightness, "set", ("value", 40));

        Assert.True(_mapper.TryMap(command, out var call, out var error));
        Assert.Null(error);
        Assert.Equal("light", call.Domain);
        Assert.Equal("turn_on", call.Service);
        Assert.Equal(40d, call.Data["brightness_pct"]);
    }

    [Fact]
    public void Brightness_is_clamped()
    {
        var command = Command("light.kitchen", Capability.Brightness, "set", ("value", 150));

        Assert.True(_mapper.TryMap(command, out var call, out _));
        Assert.Equal(100d, call.Data["brightness_pct"]);
    }

    [Fact]
    public void Volume_maps_to_zero_to_one_scale()
    {
        var command = Command("media_player.tv", Capability.Volume, "set", ("value", 35));

        Assert.True(_mapper.TryMap(command, out var call, out _));
        Assert.Equal("volume_set", call.Service);
        Assert.Equal(0.35, Assert.IsType<double>(call.Data["volume_level"]), 3);
    }

    [Fact]
    public void Cover_power_maps_to_open_and_close_services()
    {
        Assert.True(_mapper.TryMap(
            Command("cover.living_room", Capability.Power, "on"),
            out var openCall,
            out _));
        Assert.Equal("open_cover", openCall.Service);

        Assert.True(_mapper.TryMap(
            Command("cover.living_room", Capability.Power, "off"),
            out var closeCall,
            out _));
        Assert.Equal("close_cover", closeCall.Service);
    }

    [Fact]
    public void Lock_state_maps_to_lock_services()
    {
        Assert.True(_mapper.TryMap(
            Command("lock.front_door", Capability.LockState, "unlock"),
            out var unlockCall,
            out _));
        Assert.Equal("lock", unlockCall.Domain);
        Assert.Equal("unlock", unlockCall.Service);

        Assert.True(_mapper.TryMap(
            Command("lock.front_door", Capability.LockState, "lock"),
            out var lockCall,
            out _));
        Assert.Equal("lock", lockCall.Domain);
        Assert.Equal("lock", lockCall.Service);
    }

    [Fact]
    public void Fan_mode_maps_enum_to_percentage()
    {
        var command = Command("fan.bathroom", Capability.FanMode, "set", ("value", "medium"));

        Assert.True(_mapper.TryMap(command, out var call, out _));
        Assert.Equal("fan", call.Domain);
        Assert.Equal("set_percentage", call.Service);
        Assert.Equal(66, call.Data["percentage"]);
    }

    [Fact]
    public void Color_maps_hs_color_array()
    {
        var command = Command("light.kitchen", Capability.Color, "set", ("h", 120), ("s", 80));

        Assert.True(_mapper.TryMap(command, out var call, out _));
        var hs = Assert.IsType<double[]>(call.Data["hs_color"]);
        Assert.Equal(120d, hs[0]);
        Assert.Equal(80d, hs[1]);
    }

    [Fact]
    public void Unsupported_capability_for_domain_is_rejected()
    {
        var command = Command("switch.kitchen", Capability.Brightness, "set", ("value", 50));

        Assert.False(_mapper.TryMap(command, out _, out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void Invalid_power_action_is_rejected()
    {
        var command = Command("light.kitchen", Capability.Power, "toggle");

        Assert.False(_mapper.TryMap(command, out _, out var error));
        Assert.Contains("on/off", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Parameters_accept_json_elements()
    {
        var parameters = new Dictionary<string, object?>
        {
            ["value"] = JsonSerializer.SerializeToElement(30)
        };
        var command = new AdapterCommand(
            "light.kitchen",
            Guid.NewGuid(),
            Capability.Brightness,
            "set",
            parameters);

        Assert.True(_mapper.TryMap(command, out var call, out _));
        Assert.Equal(30d, call.Data["brightness_pct"]);
    }

    private static AdapterCommand Command(
        string entityId,
        Capability capability,
        string action,
        params (string Key, object? Value)[] parameters)
    {
        return new AdapterCommand(
            entityId,
            Guid.NewGuid(),
            capability,
            action,
            parameters.ToDictionary(x => x.Key, x => x.Value));
    }
}
