using HomeAI.Devices.Abstractions;
using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;

namespace HomeAI.Automation.Rules;

public interface IConditionEvaluator
{
    bool Evaluate(
        ConditionNode? node,
        Guid homeId,
        DateTimeOffset now,
        out Dictionary<string, bool> trace);
}

public sealed class ConditionEvaluator : IConditionEvaluator
{
    private readonly IDeviceStateStore _stateStore;
    private readonly IDeviceQueryService _devices;

    public ConditionEvaluator(IDeviceStateStore stateStore, IDeviceQueryService devices)
    {
        _stateStore = stateStore;
        _devices = devices;
    }

    public bool Evaluate(
        ConditionNode? node,
        Guid homeId,
        DateTimeOffset now,
        out Dictionary<string, bool> trace)
    {
        trace = new Dictionary<string, bool>();

        if (node is null)
        {
            return true;
        }

        return EvaluateNode(node, homeId, now, trace, string.Empty);
    }

    private bool EvaluateNode(
        ConditionNode node,
        Guid homeId,
        DateTimeOffset now,
        Dictionary<string, bool> trace,
        string path)
    {
        var result = node.Type switch
        {
            "all" => (node.All ?? [])
                .Select((child, index) => (child, index))
                .All(item => EvaluateNode(item.child, homeId, now, trace, $"{path}{item.index}.")),
            "any" => (node.Any ?? [])
                .Select((child, index) => (child, index))
                .Any(item => EvaluateNode(item.child, homeId, now, trace, $"{path}{item.index}.")),
            "not" => node.Not is not null && !EvaluateNode(node.Not, homeId, now, trace, $"{path}not."),
            "device_state" => EvaluateDeviceState(node),
            "numeric" => EvaluateNumeric(node),
            "time_window" => EvaluateTimeWindow(node, now),
            "device_online" => EvaluateOnline(node, homeId),
            "home_occupancy" => EvaluateOccupancy(node, homeId),
            _ => false
        };

        trace[$"{path}{node.Type}"] = result;
        return result;
    }

    private bool EvaluateDeviceState(ConditionNode node)
    {
        if (node.DeviceId is null || !TryParseCapability(node.Capability, out var capability))
        {
            return false;
        }

        var state = _stateStore.Get(node.DeviceId.Value);

        return state is not null
            && state.Online
            && state.Values.TryGetValue(capability, out var value)
            && string.Equals(StateValues.AsString(value), node.EqualsValue, StringComparison.OrdinalIgnoreCase);
    }

    private bool EvaluateNumeric(ConditionNode node)
    {
        if (node.DeviceId is null || !TryParseCapability(node.Capability, out var capability))
        {
            return false;
        }

        var state = _stateStore.Get(node.DeviceId.Value);

        return state is not null
            && state.Values.TryGetValue(capability, out var value)
            && StateValues.AsDouble(value) is { } actual
            && node.Value is { } target
            && StateValues.Compare(actual, node.Op, target);
    }

    private static bool EvaluateTimeWindow(ConditionNode node, DateTimeOffset now)
    {
        if (!TryParseTime(node.Start, out var start) || !TryParseTime(node.End, out var end))
        {
            return false;
        }

        var current = now.TimeOfDay;

        return start <= end
            ? current >= start && current <= end
            : current >= start || current <= end;
    }

    private bool EvaluateOnline(ConditionNode node, Guid homeId)
    {
        if (node.DeviceId is null)
        {
            return false;
        }

        var state = _stateStore.Get(node.DeviceId.Value);
        return state?.Online ?? false;
    }

    private bool EvaluateOccupancy(ConditionNode node, Guid homeId)
    {
        var devices = _devices.ListAsync(homeId, null, DeviceType.Radar, false, 200)
            .GetAwaiter()
            .GetResult();

        var anyoneHome = devices.Any(device =>
            device.Online
            && device.Values.TryGetValue(Capability.Presence, out var value)
            && value is bool occupied
            && occupied);

        return node.Occupancy switch
        {
            "anyone_home" => anyoneHome,
            "anyone_away" or "all_away" => !anyoneHome,
            _ => false
        };
    }

    private static bool TryParseCapability(string? value, out Capability capability)
        => Enum.TryParse(value, ignoreCase: true, out capability);

    private static bool TryParseTime(string? value, out TimeSpan time)
        => TimeSpan.TryParse(value, out time);
}
