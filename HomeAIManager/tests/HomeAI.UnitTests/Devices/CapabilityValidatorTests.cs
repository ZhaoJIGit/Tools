using System.Text.Json;
using HomeAI.Devices.Capabilities;
using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;
using HomeAI.Shared.Results;

namespace HomeAI.UnitTests.Devices;

public sealed class CapabilityValidatorTests
{
    private readonly CapabilityValidator _validator = new(CapabilityCatalog.Default);

    [Fact]
    public void Accepts_valid_brightness()
    {
        var result = _validator.Validate(
            Device(DeviceType.Light),
            Capability.Brightness,
            "set",
            Params(("value", 40)));

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Rejects_out_of_range_brightness()
    {
        var result = _validator.Validate(
            Device(DeviceType.Light),
            Capability.Brightness,
            "set",
            Params(("value", 101)));

        Assert.False(result.IsValid);
        Assert.Equal(ErrorCodes.DeviceCommandInvalid, result.ErrorCode);
    }

    [Fact]
    public void Rejects_non_integer_for_integer_capability()
    {
        var result = _validator.Validate(
            Device(DeviceType.Light),
            Capability.Brightness,
            "set",
            Params(("value", 40.5)));

        Assert.False(result.IsValid);
        Assert.Equal(ErrorCodes.DeviceCommandInvalid, result.ErrorCode);
    }

    [Fact]
    public void Rejects_capability_not_supported_by_device_type()
    {
        var result = _validator.Validate(
            Device(DeviceType.Outlet),
            Capability.Brightness,
            "set",
            Params(("value", 40)));

        Assert.False(result.IsValid);
        Assert.Equal(ErrorCodes.DeviceCapabilityUnsupported, result.ErrorCode);
    }

    [Fact]
    public void Rejects_write_to_read_only_capability()
    {
        var result = _validator.Validate(
            Device(DeviceType.Radar),
            Capability.Presence,
            "set",
            Params(("value", true)));

        Assert.False(result.IsValid);
        Assert.Equal(ErrorCodes.DeviceCapabilityReadOnly, result.ErrorCode);
    }

    [Fact]
    public void Rejects_unknown_parameters()
    {
        var result = _validator.Validate(
            Device(DeviceType.Light),
            Capability.Brightness,
            "set",
            Params(("value", 40), ("bogus", 1)));

        Assert.False(result.IsValid);
        Assert.Equal(ErrorCodes.DeviceCommandInvalid, result.ErrorCode);
    }

    [Fact]
    public void Power_action_on_needs_no_value()
    {
        var result = _validator.Validate(
            Device(DeviceType.Light),
            Capability.Power,
            "on",
            Params());

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Playback_and_lock_actions_need_no_value()
    {
        Assert.True(_validator.Validate(
            Device(DeviceType.MediaPlayer),
            Capability.Playback,
            "play",
            Params()).IsValid);

        Assert.True(_validator.Validate(
            Device(DeviceType.Lock),
            Capability.LockState,
            "unlock",
            Params()).IsValid);
    }

    [Fact]
    public void Rejects_invalid_power_action()
    {
        var result = _validator.Validate(
            Device(DeviceType.Light),
            Capability.Power,
            "toggle",
            Params());

        Assert.False(result.IsValid);
        Assert.Equal(ErrorCodes.DeviceCommandInvalid, result.ErrorCode);
    }

    [Fact]
    public void Accepts_target_temperature_within_range()
    {
        var result = _validator.Validate(
            Device(DeviceType.Climate),
            Capability.TargetTemperature,
            "set",
            Params(("value", 26.5)));

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Rejects_target_temperature_out_of_range()
    {
        var result = _validator.Validate(
            Device(DeviceType.Climate),
            Capability.TargetTemperature,
            "set",
            Params(("value", 40)));

        Assert.False(result.IsValid);
    }

    [Fact]
    public void Accepts_hs_color()
    {
        var result = _validator.Validate(
            Device(DeviceType.Light),
            Capability.Color,
            "set",
            Params(("h", 120), ("s", 80)));

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Rejects_invalid_hue()
    {
        var result = _validator.Validate(
            Device(DeviceType.Light),
            Capability.Color,
            "set",
            Params(("h", 400), ("s", 80)));

        Assert.False(result.IsValid);
    }

    [Fact]
    public void Accepts_json_element_value()
    {
        var result = _validator.Validate(
            Device(DeviceType.Light),
            Capability.Brightness,
            "set",
            Params(("value", JsonSerializer.SerializeToElement(40))));

        Assert.True(result.IsValid);
    }

    private static DeviceDescriptor Device(DeviceType deviceType)
        => new(
            $"test.{deviceType.ToString().ToLowerInvariant()}",
            deviceType.ToString(),
            deviceType,
            Brand: null,
            CapabilityCatalog.Default.Describe(deviceType));

    private static IReadOnlyDictionary<string, object?> Params(
        params (string Key, object? Value)[] items)
        => items.ToDictionary(item => item.Key, item => item.Value);
}
