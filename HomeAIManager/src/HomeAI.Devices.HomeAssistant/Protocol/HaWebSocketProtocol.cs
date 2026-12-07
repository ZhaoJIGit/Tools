using System.Text.Json;
using HomeAI.Devices.HomeAssistant.Protocol;

namespace HomeAI.Devices.HomeAssistant.Protocol;

public static class HaWebSocketProtocol
{
    /// <summary>
    /// 解析 state_changed 事件中的 new_state 为统一 DTO。
    /// </summary>
    public static HaStateDto? ParseStateChange(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("type", out var type)
            || type.GetString() != "event"
            || !root.TryGetProperty("event", out var eventElement)
            || !eventElement.TryGetProperty("data", out var data)
            || !data.TryGetProperty("new_state", out var newState)
            || newState.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (!data.TryGetProperty("entity_id", out var entityIdElement)
            || entityIdElement.ValueKind != JsonValueKind.String
            || !newState.TryGetProperty("state", out var stateElement)
            || stateElement.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        Dictionary<string, JsonElement>? attributes = null;

        if (newState.TryGetProperty("attributes", out var attributesElement)
            && attributesElement.ValueKind == JsonValueKind.Object)
        {
            attributes = attributesElement.EnumerateObject()
                .ToDictionary(property => property.Name, property => property.Value.Clone());
        }

        return new HaStateDto(
            entityIdElement.GetString()!,
            stateElement.GetString()!,
            attributes,
            ParseDate(newState, "last_changed"),
            ParseDate(newState, "last_updated"));
    }

    private static DateTimeOffset? ParseDate(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(value.GetString(), out var parsed)
                ? parsed
                : null;
    }
}
