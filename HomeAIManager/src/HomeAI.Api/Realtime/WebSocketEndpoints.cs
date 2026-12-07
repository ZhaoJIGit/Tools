using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace HomeAI.Api.Realtime;

public static class WebSocketEndpoints
{
    public static IEndpointRouteBuilder MapWebSocketEndpoints(this IEndpointRouteBuilder app)
    {
        app.Map("/ws/events", HandleAsync);
        return app;
    }

    private static async Task HandleAsync(HttpContext context, RealtimeHub hub)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsync("WebSocket required");
            return;
        }

        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        var registration = hub.Register();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);

        var sendTask = SendLoopAsync(socket, registration.Reader, cts.Token);
        var receiveTask = ReceiveLoopAsync(socket, hub, registration.Id, cts.Token);

        await Task.WhenAny(sendTask, receiveTask);
        cts.Cancel();
        hub.Unregister(registration.Id);

        try
        {
            await Task.WhenAll(sendTask, receiveTask);
        }
        catch (OperationCanceledException)
        {
        }
        catch (WebSocketException)
        {
        }
    }

    private static async Task SendLoopAsync(
        WebSocket socket,
        System.Threading.Channels.ChannelReader<string> reader,
        CancellationToken cancellationToken)
    {
        await foreach (var message in reader.ReadAllAsync(cancellationToken))
        {
            var bytes = Encoding.UTF8.GetBytes(message);
            await socket.SendAsync(bytes, WebSocketMessageType.Text, true, cancellationToken);
        }
    }

    private static async Task ReceiveLoopAsync(
        WebSocket socket,
        RealtimeHub hub,
        Guid clientId,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[4096];

        while (socket.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
        {
            var result = await socket.ReceiveAsync(buffer, cancellationToken);

            if (result.MessageType == WebSocketMessageType.Close)
            {
                await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", cancellationToken);
                return;
            }

            var json = Encoding.UTF8.GetString(buffer, 0, result.Count);

            try
            {
                using var document = JsonDocument.Parse(json);
                var root = document.RootElement;

                if (!root.TryGetProperty("type", out var type) || type.GetString() != "subscribe")
                {
                    continue;
                }

                var topics = root.TryGetProperty("topics", out var topicsElement)
                    && topicsElement.ValueKind == JsonValueKind.Array
                    ? topicsElement.EnumerateArray()
                        .Where(item => item.ValueKind == JsonValueKind.String)
                        .Select(item => item.GetString()!)
                        .ToList()
                    : [];

                hub.Subscribe(clientId, topics);
                hub.Send(clientId, new { type = "ready", topics });
            }
            catch (JsonException)
            {
                hub.Send(clientId, new { type = "error", message = "无效的订阅消息" });
            }
        }
    }
}
