using System.Text.Json.Nodes;
using HomeAI.Domain.Enums;

namespace HomeAI.Ai.Models;

public enum ThinkingMode
{
    Disabled,
    Enabled,
    Auto
}

public enum ReasoningEffort
{
    Low,
    High,
    Max
}

public enum ChatFinishReason
{
    Stop,
    Length,
    ToolCalls,
    ContentFilter,
    InsufficientSystemResource,
    Aborted,
    Error
}

public sealed record ChatUsage(int PromptTokens, int CompletionTokens)
{
    public int TotalTokens => PromptTokens + CompletionTokens;
}

public sealed record ToolCall(string Id, string Name, string ArgumentsJson);

public sealed record ToolDefinition(
    string Name,
    string Description,
    JsonObject Parameters,
    bool ReadOnly = true,
    bool RequiresConfirmation = false,
    TimeSpan? Timeout = null);

public sealed record ChatMessageDto(
    ChatRole Role,
    string Content,
    string? ToolCallId = null,
    IReadOnlyList<ToolCall>? ToolCalls = null,
    string? ReasoningContent = null);

public sealed record ChatRequest(
    string Model,
    IReadOnlyList<ChatMessageDto> Messages,
    IReadOnlyList<ToolDefinition>? Tools = null,
    double? Temperature = null,
    int? MaxTokens = null,
    ThinkingMode? Thinking = null,
    ReasoningEffort? ReasoningEffort = null,
    string? UserId = null);

/// <summary>
/// 模型流式事件。reasoning 内容只展示/审计，禁止回传到下一轮请求。
/// </summary>
public abstract record ChatStreamEvent
{
    public sealed record ContentDelta(string Text) : ChatStreamEvent;

    public sealed record ReasoningDelta(string Text) : ChatStreamEvent;

    public sealed record ToolCallDelta(
        int Index,
        string? Id,
        string? Name,
        string ArgumentsFragment) : ChatStreamEvent;

    public sealed record ToolCallsCompleted(IReadOnlyList<ToolCall> Calls) : ChatStreamEvent;

    public sealed record Completed(ChatFinishReason FinishReason, ChatUsage? Usage) : ChatStreamEvent;

    public sealed record Failed(string Code, string Message, bool Retryable) : ChatStreamEvent;
}

public sealed record ModelCapabilities(
    bool SupportsToolCalling,
    bool SupportsThinking,
    bool SupportsStrictTools,
    bool SupportsVision,
    int MaxContextTokens)
{
    /// <summary>通用默认值；DeepSeek/OpenAI 兼容实现会按模型配置覆盖。</summary>
    public static ModelCapabilities Default { get; } = new(
        SupportsToolCalling: true,
        SupportsThinking: false,
        SupportsStrictTools: false,
        SupportsVision: false,
        MaxContextTokens: 64_000);
}
