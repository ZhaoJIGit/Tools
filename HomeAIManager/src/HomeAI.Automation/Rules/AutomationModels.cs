using System.Text.Json;
using System.Text.Json.Serialization;
using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;

namespace HomeAI.Automation.Rules;

public sealed class TriggerDefinition
{
    public string Type { get; set; } = "device_state";
    public Guid? DeviceId { get; set; }
    public string? Capability { get; set; }
    public string? To { get; set; }
    public string? From { get; set; }
    public string? Op { get; set; }
    public double? Value { get; set; }
    public int ForSeconds { get; set; }
    public string? At { get; set; }
    public List<string>? Days { get; set; }
    public Guid? SceneId { get; set; }
}

public sealed class ConditionNode
{
    public string Type { get; set; } = "all";
    public List<ConditionNode>? All { get; set; }
    public List<ConditionNode>? Any { get; set; }
    public ConditionNode? Not { get; set; }
    public Guid? DeviceId { get; set; }
    public string? Capability { get; set; }

    [JsonPropertyName("equals")]
    public string? EqualsValue { get; set; }

    public string? Op { get; set; }
    public double? Value { get; set; }
    public string? Start { get; set; }
    public string? End { get; set; }
    public string? Occupancy { get; set; }
}

public sealed class ActionDefinition
{
    public string Type { get; set; } = "device";
    public Guid? DeviceId { get; set; }
    public string? Capability { get; set; }
    public string? Action { get; set; }
    public Dictionary<string, object?> Parameters { get; set; } = new();
    public Guid? SceneId { get; set; }
    public int Seconds { get; set; }
    public string? Message { get; set; }
    public bool ContinueOnError { get; set; } = true;
}

public sealed class AutomationRuleDefinition
{
    public Guid Id { get; set; }
    public Guid HomeId { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public int Priority { get; set; } = 50;
    public ConflictPolicy ConflictPolicy { get; set; } = ConflictPolicy.Skip;
    public TriggerDefinition Trigger { get; set; } = new();
    public ConditionNode? Conditions { get; set; }
    public List<ActionDefinition> Actions { get; set; } = new();
    public bool ContinueOnError { get; set; }
    public int CooldownSeconds { get; set; }
    public int? MaxRunsPerHour { get; set; }
}

public sealed class AutomationRunSummary
{
    public Guid Id { get; set; }
    public Guid AutomationId { get; set; }
    public DateTimeOffset TriggeredAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public string Status { get; set; } = "Running";
    public string? SkipReason { get; set; }
    public int? DurationMs { get; set; }
    public string? TriggerSnapshotJson { get; set; }
    public string? ConditionResultJson { get; set; }
    public string? ActionResultJson { get; set; }
}

/// <summary>触发事件摘要；与执行记录一起持久化，用于解释「为什么触发」。</summary>
public sealed class TriggerSnapshot
{
    public string TriggerType { get; set; } = string.Empty;
    public Guid? DeviceId { get; set; }
    public string? Capability { get; set; }
    public string? To { get; set; }
    public string? From { get; set; }
    public string? Op { get; set; }
    public double? Value { get; set; }
    public Guid? SceneId { get; set; }
    public string? At { get; set; }
    public DateTimeOffset ObservedAt { get; set; }
    public Guid? EventDeviceId { get; set; }
    public Dictionary<string, object?>? EventValues { get; set; }
}

/// <summary>延时动作续跑上下文：规则、执行记录、下一个动作下标与已完成结果。</summary>
public sealed class AutomationDelayPayload
{
    public Guid AutomationId { get; set; }
    public Guid RunId { get; set; }
    public int NextActionIndex { get; set; }
    public string? PriorResultsJson { get; set; }
}

public static class TriggerSnapshotFactory
{
    public static string Create(
        TriggerDefinition trigger,
        DeviceStateChanged? change,
        DateTimeOffset observedAt)
    {
        var snapshot = new TriggerSnapshot
        {
            TriggerType = trigger.Type,
            DeviceId = trigger.DeviceId,
            Capability = trigger.Capability,
            To = trigger.To,
            From = trigger.From,
            Op = trigger.Op,
            Value = trigger.Value,
            SceneId = trigger.SceneId,
            At = trigger.At,
            ObservedAt = observedAt,
            EventDeviceId = change?.DeviceId,
            EventValues = change?.State.Values?
                .ToDictionary(pair => pair.Key.ToString(), pair => pair.Value)
        };

        return AutomationJson.Serialize(snapshot);
    }
}

public static class AutomationJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = false
    };

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static T? Deserialize<T>(string? json)
        => string.IsNullOrWhiteSpace(json) ? default : JsonSerializer.Deserialize<T>(json, Options);
}

public static class StateValues
{
    public static bool TryGet(
        IReadOnlyDictionary<Capability, object?> values,
        Capability capability,
        out object? value)
        => values.TryGetValue(capability, out value);

    public static string? AsString(object? value)
        => value?.ToString();

    public static double? AsDouble(object? value)
    {
        if (value is null)
        {
            return null;
        }

        if (value is JsonElement element)
        {
            return element.ValueKind == JsonValueKind.Number ? element.GetDouble() : null;
        }

        return double.TryParse(
            Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture),
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture,
            out var parsed)
            ? parsed
            : null;
    }

    public static bool Compare(double actual, string? op, double target) => op switch
    {
        "lt" => actual < target,
        "lte" => actual <= target,
        "gt" => actual > target,
        "gte" => actual >= target,
        "eq" => Math.Abs(actual - target) < 0.0001,
        "neq" => Math.Abs(actual - target) >= 0.0001,
        _ => false
    };
}
