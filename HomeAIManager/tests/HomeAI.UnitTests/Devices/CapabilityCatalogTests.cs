using HomeAI.Devices.Capabilities;
using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;

namespace HomeAI.UnitTests.Devices;

public sealed class CapabilityCatalogTests
{
    private readonly CapabilityCatalog _catalog = CapabilityCatalog.Default;

    [Fact]
    public void All_capability_enum_values_are_defined()
    {
        foreach (var capability in Enum.GetValues<Capability>())
        {
            Assert.True(
                _catalog.TryGet(capability, out var definition),
                $"缺少能力定义：{capability}");
            Assert.Equal(capability, definition.Capability);
        }
    }

    [Fact]
    public void Light_supports_lighting_capabilities_only()
    {
        Assert.True(_catalog.IsSupported(DeviceType.Light, Capability.Power));
        Assert.True(_catalog.IsSupported(DeviceType.Light, Capability.Brightness));
        Assert.True(_catalog.IsSupported(DeviceType.Light, Capability.ColorTemperature));
        Assert.True(_catalog.IsSupported(DeviceType.Light, Capability.Color));

        Assert.False(_catalog.IsSupported(DeviceType.Light, Capability.LockState));
        Assert.False(_catalog.IsSupported(DeviceType.Light, Capability.TargetTemperature));
        Assert.False(_catalog.IsSupported(DeviceType.Light, Capability.Position));
    }

    [Fact]
    public void Climate_and_cover_have_expected_capabilities()
    {
        Assert.True(_catalog.IsSupported(DeviceType.Climate, Capability.TargetTemperature));
        Assert.True(_catalog.IsSupported(DeviceType.Climate, Capability.HvacMode));
        Assert.True(_catalog.IsSupported(DeviceType.Climate, Capability.FanMode));

        Assert.True(_catalog.IsSupported(DeviceType.Cover, Capability.Position));
        Assert.False(_catalog.IsSupported(DeviceType.Cover, Capability.Volume));

        Assert.True(_catalog.IsSupported(DeviceType.Lock, Capability.LockState));
    }

    [Fact]
    public void Describe_returns_writable_descriptors_for_device_type()
    {
        var capabilities = _catalog.Describe(DeviceType.Light);

        Assert.Contains(capabilities, item => item.Capability == Capability.Brightness && item.Writable);
        Assert.Contains(capabilities, item => item.Capability == Capability.Color);
        Assert.DoesNotContain(capabilities, item => item.Capability == Capability.Presence);
        Assert.All(capabilities, item => Assert.True(item.Writable));
    }

    [Fact]
    public void Read_only_capability_is_not_writable()
    {
        var definition = _catalog.Get(Capability.Presence);

        Assert.False(definition.Writable);
        Assert.Equal(CapabilityValueKind.Boolean, definition.ValueKind);
        Assert.Contains(DeviceType.Radar, definition.ApplicableDeviceTypes);
    }

    [Fact]
    public void Action_support_is_capability_specific()
    {
        Assert.True(CapabilityCatalog.IsActionSupported(Capability.Power, "on"));
        Assert.True(CapabilityCatalog.IsActionSupported(Capability.Power, "turn_off"));
        Assert.False(CapabilityCatalog.IsActionSupported(Capability.Power, "toggle"));

        Assert.True(CapabilityCatalog.IsActionSupported(Capability.LockState, "unlock"));
        Assert.True(CapabilityCatalog.IsActionSupported(Capability.Playback, "play"));
        Assert.True(CapabilityCatalog.IsActionSupported(Capability.Brightness, "set"));
        Assert.False(CapabilityCatalog.IsActionSupported(Capability.Brightness, "on"));
    }
}
