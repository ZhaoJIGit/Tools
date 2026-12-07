using System.Text.Json;
using HomeAI.Devices.HomeAssistant.Protocol;

namespace HomeAI.UnitTests.Devices;

public sealed class HaWebSocketProtocolTests
{
    [Fact]
    public void Parses_state_changed_event_into_dto()
    {
        const string json = """
            {
              "id": 1,
              "type": "event",
              "event": {
                "event_type": "state_changed",
                "data": {
                  "entity_id": "light.kitchen",
                  "old_state": { "state": "off" },
                  "new_state": {
                    "entity_id": "light.kitchen",
                    "state": "on",
                    "attributes": { "friendly_name": "厨房灯", "brightness": 128 },
                    "last_changed": "2026-01-01T00:00:00+00:00",
                    "last_updated": "2026-01-01T00:00:00+00:00"
                  }
                }
              }
            }
            """;

        using var document = JsonDocument.Parse(json);
        var state = HaWebSocketProtocol.ParseStateChange(document.RootElement);

        Assert.NotNull(state);
        Assert.Equal("light.kitchen", state.EntityId);
        Assert.Equal("on", state.State);
        Assert.Equal("厨房灯", state.Attributes!["friendly_name"].GetString());
        Assert.NotNull(state.LastUpdated);
    }

    [Fact]
    public void Ignores_non_state_events()
    {
        using var document = JsonDocument.Parse("""{"type":"result","success":true}""");

        Assert.Null(HaWebSocketProtocol.ParseStateChange(document.RootElement));
    }
}
