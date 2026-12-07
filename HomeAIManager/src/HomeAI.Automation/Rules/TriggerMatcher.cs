using HomeAI.Devices.Abstractions;
using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;

namespace HomeAI.Automation.Rules;

public static class TriggerMatcher
{
    public static bool Matches(
        TriggerDefinition trigger,
        DeviceStateChanged? change,
        IDeviceStateStore stateStore,
        DateTimeOffset now)
    {
        return trigger.Type switch
        {
            "device_state" => MatchesDeviceState(trigger, change, stateStore, stateStoreTime: now),
            "numeric" => MatchesNumeric(trigger, stateStore),
            "time" => MatchesTime(trigger, now),
            _ => false
        };
    }

    public static bool Holds(TriggerDefinition trigger, IDeviceStateStore stateStore, DateTimeOffset now)
    {
        return trigger.Type switch
        {
            "device_state" => MatchesDeviceState(trigger, change: null, stateStore, stateStoreTime: now),
            "numeric" => MatchesNumeric(trigger, stateStore),
            "time" => MatchesTime(trigger, now),
            _ => false
        };
    }

    private static bool MatchesDeviceState(
        TriggerDefinition trigger,
        DeviceStateChanged? change,
        IDeviceStateStore stateStore,
        DateTimeOffset stateStoreTime)
    {
        if (trigger.DeviceId is null || !TryParse(trigger.Capability, out var capability))
        {
            return false;
        }

        var deviceId = trigger.DeviceId.Value;
        var current = stateStore.Get(deviceId);

        if (current is null || !current.Values.TryGetValue(capability, out var currentValue))
        {
            return false;
        }

        var currentText = StateValues.AsString(currentValue);

        if (change is not null && change.DeviceId != deviceId)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(trigger.To)
            && !string.Equals(currentText, trigger.To, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(trigger.From) && change?.Previous is { } previous
            && previous.Values.TryGetValue(capability, out var previousValue)
            && !string.Equals(StateValues.AsString(previousValue), trigger.From, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return true;
    }

    private static bool MatchesNumeric(TriggerDefinition trigger, IDeviceStateStore stateStore)
    {
        if (trigger.DeviceId is null || !TryParse(trigger.Capability, out var capability))
        {
            return false;
        }

        var state = stateStore.Get(trigger.DeviceId.Value);

        return state is not null
            && state.Values.TryGetValue(capability, out var value)
            && StateValues.AsDouble(value) is { } actual
            && trigger.Value is { } target
            && StateValues.Compare(actual, trigger.Op, target);
    }

    private static bool MatchesTime(TriggerDefinition trigger, DateTimeOffset now)
    {
        if (!TimeSpan.TryParse(trigger.At, out var at))
        {
            return false;
        }

        if (now.TimeOfDay.Hours != at.Hours || now.TimeOfDay.Minutes != at.Minutes)
        {
            return false;
        }

        return trigger.Days is not { Count: > 0 }
            || trigger.Days.Contains(now.DayOfWeek.ToString()[..3], StringComparer.OrdinalIgnoreCase);
    }

    private static bool TryParse(string? value, out Capability capability)
        => Enum.TryParse(value, ignoreCase: true, out capability);
}
