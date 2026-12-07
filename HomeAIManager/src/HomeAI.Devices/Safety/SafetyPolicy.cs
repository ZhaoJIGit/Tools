using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;

namespace HomeAI.Devices.Safety;

public enum SafetyOutcome
{
    Allowed,
    ConfirmationRequired,
    Denied
}

public sealed record SafetyContext(
    ActorType Actor,
    bool IsNight = false,
    bool IsAway = false,
    bool UserConfirmed = false);

public sealed record SafetyDecision(SafetyOutcome Outcome, string? Reason = null)
{
    public static SafetyDecision Allow() => new(SafetyOutcome.Allowed);

    public static SafetyDecision Confirm(string reason) => new(SafetyOutcome.ConfirmationRequired, reason);

    public static SafetyDecision Deny(string reason) => new(SafetyOutcome.Denied, reason);

    public bool CanProceed(bool confirmed = false)
        => Outcome == SafetyOutcome.Allowed
            || (Outcome == SafetyOutcome.ConfirmationRequired && confirmed);
}

public interface ISafetyPolicy
{
    SafetyDecision Evaluate(
        DeviceDescriptor device,
        Capability capability,
        string action,
        IReadOnlyDictionary<string, object?> parameters,
        SafetyContext context);
}

/// <summary>
/// 危险设备与危险方向的硬性规则。所有来源（AI、自动化、用户）都必须经过此处。
/// </summary>
public sealed class SafetyPolicy : ISafetyPolicy
{
    public SafetyDecision Evaluate(
        DeviceDescriptor device,
        Capability capability,
        string action,
        IReadOnlyDictionary<string, object?> parameters,
        SafetyContext context)
    {
        var normalizedAction = action.Trim().ToLowerInvariant();

        if (device.DeviceType == DeviceType.Stove
            && capability == Capability.Power
            && normalizedAction is "on" or "turn_on" or "open")
        {
            return context.Actor == ActorType.Automation
                ? SafetyDecision.Deny("自动化不得开启燃气灶")
                : context.UserConfirmed
                    ? SafetyDecision.Allow()
                    : SafetyDecision.Confirm("开启燃气灶需要用户确认");
        }

        if (capability == Capability.LockState)
        {
            var target = GetString(parameters, "value", "state") ?? normalizedAction;
            var isUnlocking = target is "unlocked" or "unlock";

            if (!isUnlocking)
            {
                return SafetyDecision.Allow();
            }

            if (context.IsNight || context.IsAway)
            {
                return context.Actor == ActorType.User && context.UserConfirmed
                    ? SafetyDecision.Allow()
                    : SafetyDecision.Deny("夜间或离家状态下不允许开启门锁");
            }

            if (context.Actor is ActorType.Ai or ActorType.Automation && !context.UserConfirmed)
            {
                return SafetyDecision.Confirm("开启门锁需要用户确认");
            }
        }

        return SafetyDecision.Allow();
    }

    private static string? GetString(
        IReadOnlyDictionary<string, object?> parameters,
        params string[] keys)
    {
        foreach (var key in keys)
        {
            if (!parameters.TryGetValue(key, out var value) || value is null)
            {
                continue;
            }

            if (value is string text)
            {
                return text.Trim().ToLowerInvariant();
            }

            if (value is System.Text.Json.JsonElement element
                && element.ValueKind == System.Text.Json.JsonValueKind.String)
            {
                return element.GetString()?.Trim().ToLowerInvariant();
            }
        }

        return null;
    }
}
