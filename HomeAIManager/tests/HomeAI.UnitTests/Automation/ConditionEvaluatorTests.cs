using HomeAI.Automation.Rules;
using HomeAI.Devices.Control;
using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;
using HomeAI.TestSupport.Tools;

namespace HomeAI.UnitTests.Automation;

public sealed class ConditionEvaluatorTests
{
    [Fact]
    public void Evaluates_numeric_and_time_window()
    {
        var now = new DateTimeOffset(2026, 1, 1, 20, 0, 0, TimeSpan.Zero);
        var deviceId = Guid.NewGuid();
        var store = new DeviceStateStore();
        store.Apply(new DeviceState(
            deviceId,
            true,
            new Dictionary<Capability, object?>
            {
                [Capability.Illuminance] = 30.0,
                [Capability.Power] = "on"
            },
            now,
            "test"));

        var evaluator = new ConditionEvaluator(store, new FakeDeviceQueryService());
        var node = new ConditionNode
        {
            Type = "all",
            All =
            [
                new ConditionNode
                {
                    Type = "numeric",
                    DeviceId = deviceId,
                    Capability = "Illuminance",
                    Op = "lt",
                    Value = 50
                },
                new ConditionNode
                {
                    Type = "time_window",
                    Start = "18:00",
                    End = "23:59"
                },
                new ConditionNode
                {
                    Type = "device_state",
                    DeviceId = deviceId,
                    Capability = "Power",
                    EqualsValue = "on"
                }
            ]
        };

        Assert.True(evaluator.Evaluate(node, Guid.NewGuid(), now, out var trace));
        Assert.NotEmpty(trace);
    }

    [Fact]
    public void Not_inverts_child()
    {
        var now = DateTimeOffset.UtcNow;
        var deviceId = Guid.NewGuid();
        var store = new DeviceStateStore();
        store.Apply(new DeviceState(
            deviceId,
            true,
            new Dictionary<Capability, object?> { [Capability.Power] = "off" },
            now,
            "test"));

        var evaluator = new ConditionEvaluator(store, new FakeDeviceQueryService());
        var node = new ConditionNode
        {
            Type = "not",
            Not = new ConditionNode
            {
                Type = "device_state",
                DeviceId = deviceId,
                Capability = "Power",
                EqualsValue = "on"
            }
        };

        Assert.True(evaluator.Evaluate(node, Guid.NewGuid(), now, out _));
    }
}
