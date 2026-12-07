using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using HomeAI.Ai.Abstractions;
using HomeAI.Ai.Models;
using HomeAI.Shared.Exceptions;
using HomeAI.Shared.Results;
using Microsoft.Extensions.Logging;

namespace HomeAI.Ai.Providers.OpenAiCompatible;

/// <summary>
/// OpenAI 兼容 Chat Completions Provider（DeepSeek / OpenAI 兼容服务）。
/// 只负责协议与错误映射，不包含业务规则。
/// </summary>
public sealed class OpenAiCompatibleChatProvider : IChatModelProvider
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly AiModelConfigSnapshot _config;
    private readonly string _apiKey;
    private readonly HttpClient _httpClient;
    private readonly WireDialect _dialect;
    private readonly ILogger<OpenAiCompatibleChatProvider> _logger;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly int _maxRetries;

    public OpenAiCompatibleChatProvider(
        AiModelConfigSnapshot config,
        string apiKey,
        HttpClient httpClient,
        WireDialect dialect,
        ILogger<OpenAiCompatibleChatProvider> logger,
        Func<TimeSpan, CancellationToken, Task>? delay = null,
        int maxRetries = 2)
    {
        _config = config;
        _apiKey = apiKey;
        _httpClient = httpClient;
        _dialect = dialect;
        _logger = logger;
        _delay = delay ?? ((duration, token) => Task.Delay(duration, token));
        _maxRetries = Math.Max(0, maxRetries);

        Capabilities = new ModelCapabilities(
            SupportsToolCalling: config.SupportsTools,
            SupportsThinking: dialect == WireDialect.DeepSeek,
            SupportsStrictTools: false,
            SupportsVision: false,
            MaxContextTokens: 64_000);
    }

    public string ProviderKey => _config.ProviderKey;

    public ModelCapabilities Capabilities { get; }

    public async IAsyncEnumerable<ChatStreamEvent> StreamAsync(
        ChatRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var payload = BuildPayload(request, out _);
        var json = JsonSerializer.Serialize(payload, JsonOptions);
        var uri = BuildEndpointUri();

        HttpResponseMessage? response = null;
        var attempts = 0;

        while (true)
        {
            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, uri);
            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
            httpRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
            httpRequest.Content = new StringContent(json, Encoding.UTF8, "application/json");

            try
            {
                response = await _httpClient.SendAsync(
                    httpRequest,
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new ProviderException(
                    ErrorCodes.AiProviderUnavailable,
                    "模型请求超时",
                    _config.ProviderKey,
                    retryable: true);
            }
            catch (HttpRequestException exception) when (attempts < _maxRetries)
            {
                attempts++;

                _logger.LogWarning(
                    exception,
                    "模型连接失败，将重试 {Attempt}/{MaxRetries}",
                    attempts,
                    _maxRetries);

                await _delay(TimeSpan.FromMilliseconds(300 * attempts), cancellationToken);
                continue;
            }
            catch (HttpRequestException exception)
            {
                throw new ProviderException(
                    ErrorCodes.AiProviderUnavailable,
                    "无法连接模型服务",
                    _config.ProviderKey,
                    retryable: true,
                    innerException: exception);
            }

            if (response.IsSuccessStatusCode)
            {
                break;
            }

            var status = (int)response.StatusCode;
            var retryable = status is 429 or >= 500;

            if (retryable && attempts < _maxRetries)
            {
                var delay = GetRetryDelay(response, attempts);
                response.Dispose();
                response = null;
                attempts++;

                _logger.LogWarning(
                    "模型请求失败，将重试 {Attempt}/{MaxRetries}，状态 {Status}",
                    attempts,
                    _maxRetries,
                    status);

                await _delay(delay, cancellationToken);
                continue;
            }

            var error = CreateError(response);
            response.Dispose();
            throw error;
        }

        if (response is null)
        {
            throw new ProviderException(
                ErrorCodes.AiProviderUnavailable,
                "模型服务未返回响应",
                _config.ProviderKey,
                retryable: true);
        }

        using (response)
        {
            Stream stream;
            try
            {
                stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                throw new ProviderException(
                    ErrorCodes.AiProviderUnavailable,
                    "读取模型响应失败",
                    _config.ProviderKey,
                    retryable: true,
                    innerException: exception);
            }

            await using (stream)
            {
                var toolCalls = new SortedDictionary<int, ToolCallBuilder>();
                ChatFinishReason? finishReason = null;
                ChatUsage? usage = null;

                var frames = SseParser.ReadAsync(stream, cancellationToken)
                    .GetAsyncEnumerator(cancellationToken);

                await using (frames)
                {
                    while (true)
                    {
                        bool hasNext;

                        try
                        {
                            hasNext = await frames.MoveNextAsync();
                        }
                        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                        {
                            throw;
                        }
                        catch (OperationCanceledException)
                        {
                            throw new ProviderException(
                                ErrorCodes.AiProviderUnavailable,
                                "模型响应超时",
                                _config.ProviderKey,
                                retryable: true);
                        }
                        catch (Exception exception) when (exception is IOException or HttpRequestException)
                        {
                            throw new ProviderException(
                                ErrorCodes.AiProviderUnavailable,
                                "模型响应中断，请重试",
                                _config.ProviderKey,
                                retryable: true,
                                innerException: exception);
                        }

                        if (!hasNext)
                        {
                            break;
                        }

                        var frame = frames.Current;

                        if (frame.IsDone)
                        {
                            break;
                        }

                        if (frame.ParseError is not null)
                        {
                            yield return new ChatStreamEvent.Failed(
                                ErrorCodes.AiBadRequest,
                                frame.ParseError,
                                Retryable: false);
                            yield break;
                        }

                        var chunk = frame.Chunk!;

                        if (chunk.Usage is { } wireUsage)
                        {
                            usage = new ChatUsage(wireUsage.PromptTokens, wireUsage.CompletionTokens);
                        }

                        if (chunk.Choices is null)
                        {
                            continue;
                        }

                        foreach (var choice in chunk.Choices)
                        {
                            var delta = choice.Delta;

                            if (delta?.ReasoningContent is { Length: > 0 } reasoning)
                            {
                                yield return new ChatStreamEvent.ReasoningDelta(reasoning);
                            }

                            if (delta?.Content is { Length: > 0 } content)
                            {
                                yield return new ChatStreamEvent.ContentDelta(content);
                            }

                            if (delta?.ToolCalls is not null)
                            {
                                foreach (var wireCall in delta.ToolCalls)
                                {
                                    if (!toolCalls.TryGetValue(wireCall.Index, out var builder))
                                    {
                                        builder = new ToolCallBuilder(wireCall.Index);
                                        toolCalls[wireCall.Index] = builder;
                                    }

                                    builder.Apply(wireCall);

                                    yield return new ChatStreamEvent.ToolCallDelta(
                                        wireCall.Index,
                                        wireCall.Id,
                                        wireCall.Function?.Name,
                                        wireCall.Function?.Arguments ?? string.Empty);
                                }
                            }

                            if (!string.IsNullOrWhiteSpace(choice.FinishReason))
                            {
                                finishReason = MapFinishReason(choice.FinishReason);
                            }
                        }
                    }
                }

                if (toolCalls.Count > 0)
                {
                    yield return new ChatStreamEvent.ToolCallsCompleted(
                        toolCalls.Values.Select(builder => builder.Build()).ToList());
                }

                yield return new ChatStreamEvent.Completed(
                    finishReason ?? (toolCalls.Count > 0 ? ChatFinishReason.ToolCalls : ChatFinishReason.Stop),
                    usage);
            }
        }
    }

    private Dictionary<string, object?> BuildPayload(ChatRequest request, out bool thinkingEnabled)
    {
        var mode = request.Thinking ?? _config.ThinkingMode;
        thinkingEnabled = _dialect == WireDialect.DeepSeek
            && mode is ThinkingMode.Enabled or ThinkingMode.Auto;

        var payload = new Dictionary<string, object?>
        {
            ["model"] = string.IsNullOrWhiteSpace(request.Model) ? _config.Model : request.Model,
            ["messages"] = request.Messages.Select(ToWireMessage).ToList(),
            ["stream"] = true,
            ["stream_options"] = new Dictionary<string, object?>
            {
                ["include_usage"] = true
            }
        };

        if (request.Tools is { Count: > 0 })
        {
            payload["tools"] = request.Tools
                .Select(tool => new Dictionary<string, object?>
                {
                    ["type"] = "function",
                    ["function"] = new Dictionary<string, object?>
                    {
                        ["name"] = tool.Name,
                        ["description"] = tool.Description,
                        ["parameters"] = tool.Parameters
                    }
                })
                .ToList();

            payload["tool_choice"] = "auto";
        }

        var temperature = request.Temperature ?? _config.Temperature;
        if (!thinkingEnabled && temperature is not null)
        {
            payload["temperature"] = temperature;
        }

        var maxTokens = request.MaxTokens ?? _config.MaxTokens;
        if (maxTokens is > 0)
        {
            payload["max_tokens"] = maxTokens;
        }

        if (_dialect == WireDialect.DeepSeek)
        {
            payload["thinking"] = new Dictionary<string, object?>
            {
                ["type"] = thinkingEnabled ? "enabled" : "disabled"
            };

            if (thinkingEnabled)
            {
                var effort = request.ReasoningEffort ?? _config.ReasoningEffort;
                if (effort is not null)
                {
                    payload["reasoning_effort"] = effort.Value.ToString().ToLowerInvariant();
                }
            }
        }

        return payload;
    }

    private static Dictionary<string, object?> ToWireMessage(ChatMessageDto message)
    {
        // reasoning_content 绝不回传模型。
        var wire = new Dictionary<string, object?>
        {
            ["role"] = message.Role.ToString().ToLowerInvariant(),
            ["content"] = message.Content
        };

        if (!string.IsNullOrWhiteSpace(message.ToolCallId))
        {
            wire["tool_call_id"] = message.ToolCallId;
        }

        if (message.ToolCalls is { Count: > 0 })
        {
            wire["tool_calls"] = message.ToolCalls
                .Select(call => new Dictionary<string, object?>
                {
                    ["id"] = call.Id,
                    ["type"] = "function",
                    ["function"] = new Dictionary<string, object?>
                    {
                        ["name"] = call.Name,
                        ["arguments"] = call.ArgumentsJson
                    }
                })
                .ToList();
        }

        return wire;
    }

    private Uri BuildEndpointUri()
    {
        var baseUrl = _config.BaseUrl.TrimEnd('/');

        if (!Uri.TryCreate($"{baseUrl}/chat/completions", UriKind.Absolute, out var uri))
        {
            throw new ProviderException(
                ErrorCodes.AiBadRequest,
                "模型 BaseUrl 不是有效地址",
                _config.ProviderKey,
                retryable: false);
        }

        return uri;
    }

    private ProviderException CreateError(HttpResponseMessage response)
    {
        var status = (int)response.StatusCode;

        var (code, message, retryable) = status switch
        {
            401 or 403 => (ErrorCodes.AiUnauthorized, "模型鉴权失败，请检查 API Key", false),
            400 or 404 or 422 => (ErrorCodes.AiBadRequest, "模型请求参数不合法", false),
            402 => (ErrorCodes.AiProviderUnavailable, "模型账户余额不足", false),
            429 => (ErrorCodes.AiRateLimited, "模型请求被限流", true),
            >= 500 => (ErrorCodes.AiProviderUnavailable, "模型服务暂时不可用", true),
            _ => (ErrorCodes.AiProviderUnavailable, "模型服务返回异常状态", false)
        };

        _logger.LogWarning(
            "模型请求失败 {Provider} {Status} {Code}",
            _config.ProviderKey,
            status,
            code);

        return new ProviderException(
            code,
            $"{message}（HTTP {status}）",
            _config.ProviderKey,
            retryable);
    }

    private static TimeSpan GetRetryDelay(HttpResponseMessage response, int attempt)
    {
        if (response.Headers.RetryAfter?.Delta is { } delta)
        {
            return TimeSpan.FromSeconds(Math.Clamp(delta.TotalSeconds, 0, 10));
        }

        var milliseconds = 200 * Math.Pow(2, attempt);
        return TimeSpan.FromMilliseconds(Math.Min(milliseconds, 10_000));
    }

    private static ChatFinishReason MapFinishReason(string finishReason) => finishReason switch
    {
        "stop" => ChatFinishReason.Stop,
        "length" => ChatFinishReason.Length,
        "tool_calls" => ChatFinishReason.ToolCalls,
        "content_filter" => ChatFinishReason.ContentFilter,
        "insufficient_system_resource" => ChatFinishReason.InsufficientSystemResource,
        "aborted" => ChatFinishReason.Aborted,
        _ => ChatFinishReason.Error
    };

    private sealed class ToolCallBuilder
    {
        private readonly StringBuilder _arguments = new();

        public ToolCallBuilder(int index)
        {
            Index = index;
        }

        public int Index { get; }

        public string? Id { get; private set; }

        public string? Name { get; private set; }

        public void Apply(WireToolCall wireCall)
        {
            if (!string.IsNullOrWhiteSpace(wireCall.Id))
            {
                Id = wireCall.Id;
            }

            if (!string.IsNullOrWhiteSpace(wireCall.Function?.Name))
            {
                Name = wireCall.Function.Name;
            }

            if (!string.IsNullOrWhiteSpace(wireCall.Function?.Arguments))
            {
                _arguments.Append(wireCall.Function.Arguments);
            }
        }

        public ToolCall Build() => new(
            Id ?? $"call_{Index}",
            Name ?? "unknown",
            _arguments.ToString());
    }
}
