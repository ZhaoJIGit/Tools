using System.Text.Json.Serialization;

namespace HomeAI.Ai.Providers.OpenAiCompatible;

public enum WireDialect
{
    DeepSeek,
    OpenAiCompatible
}

internal sealed record WireChunk(
    [property: JsonPropertyName("choices")] List<WireChoice>? Choices,
    [property: JsonPropertyName("usage")] WireUsage? Usage);

internal sealed record WireChoice(
    [property: JsonPropertyName("index")] int Index,
    [property: JsonPropertyName("delta")] WireDelta? Delta,
    [property: JsonPropertyName("finish_reason")] string? FinishReason);

internal sealed record WireDelta(
    [property: JsonPropertyName("content")] string? Content,
    [property: JsonPropertyName("reasoning_content")] string? ReasoningContent,
    [property: JsonPropertyName("tool_calls")] List<WireToolCall>? ToolCalls);

internal sealed record WireToolCall(
    [property: JsonPropertyName("index")] int Index,
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("function")] WireFunction? Function);

internal sealed record WireFunction(
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("arguments")] string? Arguments);

internal sealed record WireUsage(
    [property: JsonPropertyName("prompt_tokens")] int PromptTokens,
    [property: JsonPropertyName("completion_tokens")] int CompletionTokens);
