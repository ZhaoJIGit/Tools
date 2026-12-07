using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using HomeAI.Devices.HomeAssistant.Configuration;
using HomeAI.Shared.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HomeAI.Devices.HomeAssistant.Protocol;

/// <summary>
/// HA WebSocket 状态订阅：认证、state_changed 订阅、指数退避重连。
/// 断线期间不补事件；重连后由目录同步/命令回读对账。
/// </summary>
public sealed class HaWebSocketClient
{
    private readonly IOptions<HomeAssistantOptions> _options;
    private readonly IHaTokenProvider _tokenProvider;
    private readonly HaRestClient _restClient;
    private readonly ILogger<HaWebSocketClient> _logger;

    public HaWebSocketClient(
        IOptions<HomeAssistantOptions> options,
        IHaTokenProvider tokenProvider,
        HaRestClient restClient,
        ILogger<HaWebSocketClient> logger)
    {
        _options = options;
        _tokenProvider = tokenProvider;
        _restClient = restClient;
        _logger = logger;
    }

    public async IAsyncEnumerable<HaStateDto> WatchStateChangesAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var channel = Channel.CreateUnbounded<HaStateDto>();
        _ = RunAsync(channel.Writer, cancellationToken);

        await foreach (var state in channel.Reader.ReadAllAsync(cancellationToken))
        {
            yield return state;
        }
    }

    private async Task RunAsync(ChannelWriter<HaStateDto> writer, CancellationToken cancellationToken)
    {
        var attempt = 0;

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                using var socket = new ClientWebSocket();
                await socket.ConnectAsync(BuildUri(), cancellationToken);
                await AuthenticateAsync(socket, cancellationToken);
                await SendAsync(
                    socket,
                    """{"id":1,"type":"subscribe_events","event_type":"state_changed"}""",
                    cancellationToken);

                // 每次连接（含重连）先全量对账，避免断线期间事件丢失。
                var snapshot = await _restClient.GetStatesAsync(cancellationToken);
                foreach (var state in snapshot)
                {
                    await writer.WriteAsync(state, cancellationToken);
                }

                attempt = 0;

                while (socket.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
                {
                    var json = await ReceiveTextAsync(socket, cancellationToken);

                    if (json is null)
                    {
                        break;
                    }

                    try
                    {
                        using var document = JsonDocument.Parse(json);
                        var state = HaWebSocketProtocol.ParseStateChange(document.RootElement);

                        if (state is not null)
                        {
                            await writer.WriteAsync(state, cancellationToken);
                        }
                    }
                    catch (JsonException)
                    {
                        // 忽略非状态事件/无法解析的帧。
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "HA WebSocket 连接失败，将重连");
            }

            attempt++;
            var delay = TimeSpan.FromSeconds(Math.Min(30, Math.Pow(2, Math.Min(attempt, 5))));
            await Task.Delay(delay, cancellationToken);
        }

        writer.TryComplete();
    }

    private Uri BuildUri()
    {
        var baseUrl = _options.Value.BaseUrl.TrimEnd('/');
        var websocketUrl = baseUrl
            .Replace("https://", "wss://", StringComparison.OrdinalIgnoreCase)
            .Replace("http://", "ws://", StringComparison.OrdinalIgnoreCase);

        return new Uri($"{websocketUrl}/api/websocket");
    }

    private async Task AuthenticateAsync(WebSocket socket, CancellationToken cancellationToken)
    {
        var token = _tokenProvider.GetToken()
            ?? throw new HomeAssistantException(
                ErrorCodes.DeviceAdapterUnauthorized,
                "未配置 Home Assistant 访问令牌",
                401);

        var required = await ReceiveTextAsync(socket, cancellationToken)
            ?? throw new HomeAssistantException(ErrorCodes.DeviceAdapterError, "HA WebSocket 未返回认证要求");

        using (var document = JsonDocument.Parse(required))
        {
            if (!document.RootElement.TryGetProperty("type", out var type)
                || type.GetString() != "auth_required")
            {
                throw new HomeAssistantException(ErrorCodes.DeviceAdapterError, "HA WebSocket 握手异常");
            }
        }

        var payload = JsonSerializer.Serialize(new
        {
            type = "auth",
            access_token = token
        });

        await SendAsync(socket, payload, cancellationToken);
        var response = await ReceiveTextAsync(socket, cancellationToken)
            ?? throw new HomeAssistantException(ErrorCodes.DeviceAdapterError, "HA WebSocket 认证无响应");

        using var authDocument = JsonDocument.Parse(response);
        if (!authDocument.RootElement.TryGetProperty("type", out var result)
            || result.GetString() != "auth_ok")
        {
            throw new HomeAssistantException(
                ErrorCodes.DeviceAdapterUnauthorized,
                "HA WebSocket 认证失败",
                502);
        }
    }

    private static async Task SendAsync(WebSocket socket, string json, CancellationToken cancellationToken)
    {
        await socket.SendAsync(
            Encoding.UTF8.GetBytes(json),
            WebSocketMessageType.Text,
            endOfMessage: true,
            cancellationToken);
    }

    private static async Task<string?> ReceiveTextAsync(
        WebSocket socket,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[16 * 1024];
        using var stream = new MemoryStream();

        while (true)
        {
            var result = await socket.ReceiveAsync(buffer, cancellationToken);

            if (result.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }

            stream.Write(buffer, 0, result.Count);

            if (stream.Length > 4 * 1024 * 1024)
            {
                throw new InvalidOperationException("HA WebSocket 消息过大");
            }

            if (result.EndOfMessage)
            {
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }
    }
}
