using System.Text.Json;
using System.Text.Json.Serialization;

namespace HomeAI.Devices.HomeAssistant.Protocol;

public sealed record HaStatusDto(
    [property: JsonPropertyName("message")] string Message);

public sealed record HaStateDto(
    [property: JsonPropertyName("entity_id")] string EntityId,
    [property: JsonPropertyName("state")] string State,
    [property: JsonPropertyName("attributes")] Dictionary<string, JsonElement>? Attributes,
    [property: JsonPropertyName("last_changed")] DateTimeOffset? LastChanged,
    [property: JsonPropertyName("last_updated")] DateTimeOffset? LastUpdated);

public sealed record HaServiceCall(
    string EntityId,
    string Domain,
    string Service,
    IReadOnlyDictionary<string, object?> Data);

public static class HaEntityId
{
    public static string? GetDomain(string entityId)
    {
        var separator = entityId.IndexOf('.', StringComparison.Ordinal);
        return separator <= 0 ? null : entityId[..separator];
    }
}
