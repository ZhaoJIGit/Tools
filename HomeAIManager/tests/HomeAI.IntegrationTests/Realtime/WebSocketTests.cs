using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using HomeAI.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HomeAI.IntegrationTests.Realtime;

public sealed class WebSocketTests : IClassFixture<TestWebAppFactory>
{
    private readonly TestWebAppFactory _factory;
    private readonly HttpClient _client;

    public WebSocketTests(TestWebAppFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Receives_device_state_after_command()
    {
        var ct = TestContext.Current.CancellationToken;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));

        var homeId = await GetHomeIdAsync(timeout.Token);
        var devices = await _client.GetFromJsonAsync<JsonElement>(
            $"/api/devices?homeId={homeId}&deviceType=Light&limit=1",
            timeout.Token);
        var device = devices.GetProperty("devices")[0];
        var deviceId = device.GetProperty("id").GetGuid();

        using var socket = await _factory.Server
            .CreateWebSocketClient()
            .ConnectAsync(new Uri("ws://localhost/ws/events"), timeout.Token);

        await SendAsync(socket, """{"type":"subscribe","topics":["device.state"]}""", timeout.Token);
        await ReceiveUntilAsync(socket, root => root.GetProperty("type").GetString() == "ready", timeout.Token);

        var response = await _client.PostAsJsonAsync(
            $"/api/devices/{deviceId}/commands",
            new { capability = "Power", action = "on", parameters = new { } },
            timeout.Token);
        response.EnsureSuccessStatusCode();

        var received = await ReceiveUntilAsync(
            socket,
            root =>
                root.GetProperty("type").GetString() == "device.state"
                && root.GetProperty("payload").GetProperty("deviceId").GetGuid() == deviceId
                && root.GetProperty("payload").GetProperty("values").TryGetProperty("Power", out var power)
                && power.GetString() == "on",
            timeout.Token);

        Assert.Equal("device.state", received.GetProperty("type").GetString());
    }

    private async Task<Guid> GetHomeIdAsync(CancellationToken cancellationToken)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HomeAIDbContext>();
        return await db.Homes.Select(home => home.Id).FirstAsync(cancellationToken);
    }

    private static Task SendAsync(WebSocket socket, string json, CancellationToken cancellationToken)
        => socket.SendAsync(
            Encoding.UTF8.GetBytes(json),
            WebSocketMessageType.Text,
            endOfMessage: true,
            cancellationToken);

    private static async Task<JsonElement> ReceiveUntilAsync(
        WebSocket socket,
        Func<JsonElement, bool> predicate,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[8192];

        for (var attempt = 0; attempt < 30; attempt++)
        {
            var result = await socket.ReceiveAsync(buffer, cancellationToken);

            if (result.MessageType == WebSocketMessageType.Close)
            {
                throw new InvalidOperationException("WebSocket closed before matching message");
            }

            using var document = JsonDocument.Parse(buffer.AsMemory(0, result.Count));
            var root = document.RootElement.Clone();

            if (predicate(root))
            {
                return root;
            }
        }

        throw new InvalidOperationException("未收到匹配的 WebSocket 消息");
    }
}
