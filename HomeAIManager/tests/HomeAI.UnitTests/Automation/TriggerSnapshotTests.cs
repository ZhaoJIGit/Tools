using System.Text.Json;
using HomeAI.Automation.Rules;
using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;

namespace HomeAI.UnitTests.Automation;

public sealed class TriggerSnapshotTests
{
    [Fact]
    public void Captures_trigger_and_event_state()
    {
        var now = new DateTimeOffset(2026, 1, 1, 20, 0, 0, TimeSpan.Zero);
        var deviceId = Guid.NewGuid();
        var change = new DeviceStateChanged(
            deviceId,
            new DeviceState(
                deviceId,
                true,
                new Dictionary<Capability, object?>
                {
                    [Capability.Presence] = true,
                    [Capability.Power] = "on"
                },
                now,
                "test"),
            null);

        var trigger = new TriggerDefinition
        {
            Type = "device_state",
            DeviceId = deviceId,
            Capability = "Presence",
            To = "true",
            ForSeconds = 5
        };

        var json = TriggerSnapshotFactory.Create(trigger, change, now);
        var snapshot = JsonSerializer.Deserialize<TriggerSnapshot>(json, AutomationJson.Options);

        Assert.NotNull(snapshot);
        Assert.Equal("device_state", snapshot!.TriggerType);
        Assert.Equal(deviceId, snapshot.DeviceId);
        Assert.Equal("Presence", snapshot.Capability);
        Assert.Equal("true", snapshot.To);
        Assert.Equal(now, snapshot.ObservedAt);
        Assert.Equal(deviceId, snapshot.EventDeviceId);
        Assert.NotNull(snapshot.EventValues);
        Assert.Equal("on", snapshot.EventValues!["Power"]!.ToString());
    }

    [Fact]
    public void Captures_time_trigger_without_event()
    {
        var now = new DateTimeOffset(2026, 1, 1, 23, 0, 0, TimeSpan.Zero);
        var trigger = new TriggerDefinition
        {
            Type = "time",
            At = "23:00",
            Days = ["Mon"]
        };

        var json = TriggerSnapshotFactory.Create(trigger, null, now);
        var snapshot = JsonSerializer.Deserialize<TriggerSnapshot>(json, AutomationJson.Options);

        Assert.NotNull(snapshot);
        Assert.Equal("time", snapshot!.TriggerType);
        Assert.Equal("23:00", snapshot.At);
        Assert.Null(snapshot.EventDeviceId);
        Assert.Null(snapshot.EventValues);
    }
}
