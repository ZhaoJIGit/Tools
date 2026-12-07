using HomeAI.Devices.Capabilities;
using HomeAI.Devices.Models;
using HomeAI.Devices.Safety;
using HomeAI.Domain.Enums;

namespace HomeAI.UnitTests.Devices;

public sealed class SafetyPolicyTests
{
    private readonly SafetyPolicy _policy = new();

    [Fact]
    public void Ai_stove_on_requires_confirmation()
    {
        var decision = _policy.Evaluate(
            Device(DeviceType.Stove),
            Capability.Power,
            "on",
            Params(),
            new SafetyContext(ActorType.Ai));

        Assert.Equal(SafetyOutcome.ConfirmationRequired, decision.Outcome);
        Assert.False(decision.CanProceed());
        Assert.True(decision.CanProceed(confirmed: true));
    }

    [Fact]
    public void Automation_cannot_turn_on_stove()
    {
        var decision = _policy.Evaluate(
            Device(DeviceType.Stove),
            Capability.Power,
            "on",
            Params(),
            new SafetyContext(ActorType.Automation, UserConfirmed: true));

        Assert.Equal(SafetyOutcome.Denied, decision.Outcome);
    }

    [Fact]
    public void Ai_can_turn_off_stove()
    {
        var decision = _policy.Evaluate(
            Device(DeviceType.Stove),
            Capability.Power,
            "off",
            Params(),
            new SafetyContext(ActorType.Ai));

        Assert.Equal(SafetyOutcome.Allowed, decision.Outcome);
    }

    [Fact]
    public void Ai_unlock_requires_confirmation_during_day()
    {
        var decision = _policy.Evaluate(
            Device(DeviceType.Lock),
            Capability.LockState,
            "unlock",
            Params(),
            new SafetyContext(ActorType.Ai));

        Assert.Equal(SafetyOutcome.ConfirmationRequired, decision.Outcome);
        Assert.False(decision.CanProceed());
        Assert.True(decision.CanProceed(confirmed: true));
    }

    [Fact]
    public void Ai_unlock_is_denied_at_night()
    {
        var decision = _policy.Evaluate(
            Device(DeviceType.Lock),
            Capability.LockState,
            "unlock",
            Params(),
            new SafetyContext(ActorType.Ai, IsNight: true, UserConfirmed: true));

        Assert.Equal(SafetyOutcome.Denied, decision.Outcome);
    }

    [Fact]
    public void Confirmed_user_can_unlock_at_night()
    {
        var decision = _policy.Evaluate(
            Device(DeviceType.Lock),
            Capability.LockState,
            "unlock",
            Params(),
            new SafetyContext(ActorType.User, IsNight: true, UserConfirmed: true));

        Assert.Equal(SafetyOutcome.Allowed, decision.Outcome);
    }

    [Fact]
    public void Locking_is_always_allowed()
    {
        var decision = _policy.Evaluate(
            Device(DeviceType.Lock),
            Capability.LockState,
            "lock",
            Params(),
            new SafetyContext(ActorType.Ai, IsNight: true));

        Assert.Equal(SafetyOutcome.Allowed, decision.Outcome);
    }

    [Fact]
    public void Automation_unlock_requires_confirmation()
    {
        var decision = _policy.Evaluate(
            Device(DeviceType.Lock),
            Capability.LockState,
            "set",
            Params(("value", "unlocked")),
            new SafetyContext(ActorType.Automation));

        Assert.Equal(SafetyOutcome.ConfirmationRequired, decision.Outcome);
    }

    [Fact]
    public void Normal_light_command_is_allowed()
    {
        var decision = _policy.Evaluate(
            Device(DeviceType.Light),
            Capability.Power,
            "on",
            Params(),
            new SafetyContext(ActorType.Ai));

        Assert.Equal(SafetyOutcome.Allowed, decision.Outcome);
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
