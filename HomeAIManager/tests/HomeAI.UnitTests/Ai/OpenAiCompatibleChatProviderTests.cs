using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using HomeAI.Ai.Models;
using HomeAI.Ai.Providers.OpenAiCompatible;
using HomeAI.Domain.Enums;
using HomeAI.Shared.Exceptions;
using HomeAI.Shared.Results;
using HomeAI.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;

namespace HomeAI.UnitTests.Ai;

public sealed class OpenAiCompatibleChatProviderTests
{
    [Fact]
    public async Task Request_uses_stream_thinking_and_never_replays_reasoning_content()
    {
        var ct = TestContext.Current.CancellationToken;
        string? body = null;
        string? uri = null;
        string? authorization = null;
        var handler = new StubHttpMessageHandler(async (request, token) =>
        {
            body = await request.Content!.ReadAsStringAsync(token);
            uri = request.RequestUri?.ToString();
            authorization = request.Headers.Authorization?.ToString();
            return SseResponse(TextSse);
        });

        var provider = CreateProvider(handler);
        var request = new ChatRequest(
            "deepseek-flash",
            [
                new ChatMessageDto(ChatRole.User, "你好"),
                new ChatMessageDto(ChatRole.Assistant, "旧回复", ReasoningContent: "思考内容不应回传")
            ],
            Tools:
            [
                new ToolDefinition(
                    "GetHomeStatus",
                    "查询家庭状态",
                    new JsonObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JsonObject()
                    })
            ],
            Temperature: 0.2,
            MaxTokens: 128);

        await CollectAsync(provider, request, ct);

        Assert.Equal("https://api.deepseek.com/chat/completions", uri);
        Assert.Equal("Bearer sk-test", authorization);

        using var document = JsonDocument.Parse(body!);
        var root = document.RootElement;

        Assert.True(root.GetProperty("stream").GetBoolean());
        Assert.True(root.GetProperty("stream_options").GetProperty("include_usage").GetBoolean());
        Assert.Equal("disabled", root.GetProperty("thinking").GetProperty("type").GetString());
        Assert.Equal("auto", root.GetProperty("tool_choice").GetString());
        Assert.Equal(0.2, root.GetProperty("temperature").GetDouble());
        Assert.Equal(128, root.GetProperty("max_tokens").GetInt32());
        Assert.Equal("deepseek-flash", root.GetProperty("model").GetString());

        var messages = root.GetProperty("messages").EnumerateArray().ToList();
        Assert.Equal(2, messages.Count);
        Assert.False(messages[1].TryGetProperty("reasoning_content", out _));
        Assert.Equal("assistant", messages[1].GetProperty("role").GetString());
    }

    [Fact]
    public async Task Parses_text_deltas_and_usage()
    {
        var ct = TestContext.Current.CancellationToken;
        var provider = CreateProvider(JsonHandler(TextSse));

        var events = await CollectAsync(provider, Request(), ct);

        var text = string.Concat(events.OfType<ChatStreamEvent.ContentDelta>().Select(delta => delta.Text));
        Assert.Equal("你好", text);

        var completed = Assert.Single(events.OfType<ChatStreamEvent.Completed>());
        Assert.Equal(ChatFinishReason.Stop, completed.FinishReason);
        Assert.Equal(10, completed.Usage!.PromptTokens);
        Assert.Equal(2, completed.Usage.CompletionTokens);
        Assert.Equal(12, completed.Usage.TotalTokens);
    }

    [Fact]
    public async Task Assembles_tool_call_fragments()
    {
        var ct = TestContext.Current.CancellationToken;
        var provider = CreateProvider(JsonHandler(ToolCallSse));

        var events = await CollectAsync(provider, Request(), ct);

        var arguments = string.Concat(
            events.OfType<ChatStreamEvent.ToolCallDelta>()
                .Select(delta => delta.ArgumentsFragment));

        using var document = JsonDocument.Parse(arguments);
        Assert.Equal("abc", document.RootElement.GetProperty("deviceId").GetString());

        var completedCalls = Assert.Single(events.OfType<ChatStreamEvent.ToolCallsCompleted>());
        var call = Assert.Single(completedCalls.Calls);
        Assert.Equal("call_1", call.Id);
        Assert.Equal("GetDeviceStatus", call.Name);
        Assert.Contains("abc", call.ArgumentsJson, StringComparison.Ordinal);

        var completed = Assert.Single(events.OfType<ChatStreamEvent.Completed>());
        Assert.Equal(ChatFinishReason.ToolCalls, completed.FinishReason);
    }

    [Fact]
    public async Task Maps_401_to_unauthorized_error()
    {
        var ct = TestContext.Current.CancellationToken;
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)));

        var exception = await Assert.ThrowsAsync<ProviderException>(
            () => CollectAsync(CreateProvider(handler), Request(), ct));

        Assert.Equal(ErrorCodes.AiUnauthorized, exception.Code);
        Assert.False(exception.Retryable);
    }

    [Fact]
    public async Task Retries_429_then_succeeds()
    {
        var ct = TestContext.Current.CancellationToken;
        var attempts = 0;
        var handler = new StubHttpMessageHandler((_, _) =>
        {
            attempts++;
            return Task.FromResult(attempts == 1
                ? new HttpResponseMessage(HttpStatusCode.TooManyRequests)
                : SseResponse(TextSse));
        });

        var provider = CreateProvider(handler, delay: (_, _) => Task.CompletedTask);
        var events = await CollectAsync(provider, Request(), ct);

        Assert.Equal(2, attempts);
        Assert.Contains(events, item => item is ChatStreamEvent.Completed);
    }

    [Fact]
    public async Task Retries_connection_failure_then_succeeds()
    {
        var ct = TestContext.Current.CancellationToken;
        var attempts = 0;
        var handler = new StubHttpMessageHandler((_, _) =>
        {
            attempts++;

            if (attempts == 1)
            {
                throw new HttpRequestException("SSL connection reset");
            }

            return Task.FromResult(SseResponse(TextSse));
        });

        var provider = CreateProvider(handler, delay: (_, _) => Task.CompletedTask);
        var events = await CollectAsync(provider, Request(), ct);

        Assert.Equal(2, attempts);
        Assert.Contains(events, item => item is ChatStreamEvent.Completed);
    }

    [Fact]
    public async Task Gives_up_after_connection_retry_budget()
    {
        var ct = TestContext.Current.CancellationToken;
        var attempts = 0;
        var handler = new StubHttpMessageHandler((_, _) =>
        {
            attempts++;
            throw new HttpRequestException("SSL connection reset");
        });

        var exception = await Assert.ThrowsAsync<ProviderException>(
            () => CollectAsync(CreateProvider(handler, delay: (_, _) => Task.CompletedTask), Request(), ct));

        Assert.Equal(ErrorCodes.AiProviderUnavailable, exception.Code);
        Assert.True(exception.Retryable);
        Assert.Equal(3, attempts);
    }

    [Fact]
    public async Task Timeout_maps_to_retryable_provider_unavailable()
    {
        var ct = TestContext.Current.CancellationToken;
        var handler = new StubHttpMessageHandler((_, _) =>
            throw new TaskCanceledException("timeout"));

        var exception = await Assert.ThrowsAsync<ProviderException>(
            () => CollectAsync(CreateProvider(handler), Request(), ct));

        Assert.Equal(ErrorCodes.AiProviderUnavailable, exception.Code);
        Assert.True(exception.Retryable);
    }

    [Fact]
    public async Task Gives_up_after_retry_budget()
    {
        var ct = TestContext.Current.CancellationToken;
        var attempts = 0;
        var handler = new StubHttpMessageHandler((_, _) =>
        {
            attempts++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
        });

        var exception = await Assert.ThrowsAsync<ProviderException>(
            () => CollectAsync(CreateProvider(handler, delay: (_, _) => Task.CompletedTask), Request(), ct));

        Assert.Equal(ErrorCodes.AiProviderUnavailable, exception.Code);
        Assert.True(exception.Retryable);
        Assert.Equal(3, attempts);
    }

    [Fact]
    public async Task Thinking_mode_enables_reasoning_effort_and_omits_temperature()
    {
        var ct = TestContext.Current.CancellationToken;
        string? body = null;
        var handler = new StubHttpMessageHandler(async (request, token) =>
        {
            body = await request.Content!.ReadAsStringAsync(token);
            return SseResponse(TextSse);
        });

        var provider = CreateProvider(
            handler,
            thinking: ThinkingMode.Enabled,
            effort: ReasoningEffort.High);

        await CollectAsync(provider, Request(temperature: 0.9), ct);

        using var document = JsonDocument.Parse(body!);
        var root = document.RootElement;

        Assert.Equal("enabled", root.GetProperty("thinking").GetProperty("type").GetString());
        Assert.Equal("high", root.GetProperty("reasoning_effort").GetString());
        Assert.False(root.TryGetProperty("temperature", out _));
    }

    [Fact]
    public async Task OpenAi_dialect_does_not_send_deepseek_thinking_field()
    {
        var ct = TestContext.Current.CancellationToken;
        string? body = null;
        var handler = new StubHttpMessageHandler(async (request, token) =>
        {
            body = await request.Content!.ReadAsStringAsync(token);
            return SseResponse(TextSse);
        });

        var provider = CreateProvider(handler, dialect: WireDialect.OpenAiCompatible);

        await CollectAsync(provider, Request(), ct);

        using var document = JsonDocument.Parse(body!);
        Assert.False(document.RootElement.TryGetProperty("thinking", out _));
    }

    private static OpenAiCompatibleChatProvider CreateProvider(
        StubHttpMessageHandler handler,
        WireDialect dialect = WireDialect.DeepSeek,
        ThinkingMode thinking = ThinkingMode.Disabled,
        ReasoningEffort? effort = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        var config = new AiModelConfigSnapshot(
            Guid.NewGuid(),
            "test",
            dialect == WireDialect.DeepSeek ? "deepseek" : "openai-compatible",
            "https://api.deepseek.com",
            "deepseek-flash",
            "DEEPSEEK_API_KEY",
            null,
            Temperature: 0.2,
            MaxTokens: 128,
            thinking,
            effort,
            SupportsTools: true,
            Enabled: true);

        return new OpenAiCompatibleChatProvider(
            config,
            "sk-test",
            new HttpClient(handler),
            dialect,
            NullLogger<OpenAiCompatibleChatProvider>.Instance,
            delay ?? ((_, _) => Task.CompletedTask));
    }

    private static ChatRequest Request(double? temperature = null)
        => new(
            "deepseek-flash",
            [new ChatMessageDto(ChatRole.User, "你好")],
            Temperature: temperature);

    private static async Task<List<ChatStreamEvent>> CollectAsync(
        OpenAiCompatibleChatProvider provider,
        ChatRequest request,
        CancellationToken cancellationToken)
    {
        var events = new List<ChatStreamEvent>();

        await foreach (var streamEvent in provider.StreamAsync(request, cancellationToken))
        {
            events.Add(streamEvent);
        }

        return events;
    }

    private static StubHttpMessageHandler JsonHandler(string sse)
        => new((_, _) => Task.FromResult(SseResponse(sse)));

    private static HttpResponseMessage SseResponse(string sse)
        => new(HttpStatusCode.OK)
        {
            Content = new StringContent(sse, Encoding.UTF8, "text/event-stream")
        };

    private const string TextSse = """
        data: {"choices":[{"index":0,"delta":{"role":"assistant","content":"你"}}]}

        data: {"choices":[{"index":0,"delta":{"content":"好"},"finish_reason":"stop"}],"usage":{"prompt_tokens":10,"completion_tokens":2}}

        data: [DONE]
        """;

    private const string ToolCallSse = """
        data: {"choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"id":"call_1","type":"function","function":{"name":"GetDeviceStatus","arguments":""}}]},"finish_reason":null}]}

        data: {"choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"function":{"arguments":"{\"deviceId\":\"abc\"}"}}]},"finish_reason":"tool_calls"}]}

        data: [DONE]
        """;
}
