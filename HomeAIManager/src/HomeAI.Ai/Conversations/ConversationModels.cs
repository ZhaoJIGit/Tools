using HomeAI.Ai.Models;
using HomeAI.Domain.Enums;

namespace HomeAI.Ai.Conversations;

public sealed record ConversationRecord(
    Guid Id,
    Guid HomeId,
    Guid? MemberId,
    string Title,
    Guid? ModelConfigId,
    int MessageCount,
    string? Summary,
    int SummarizedThroughSeq,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record ChatMessageRecord(
    Guid Id,
    Guid ConversationId,
    int Seq,
    ChatRole Role,
    string Content,
    string? ReasoningContent,
    IReadOnlyList<ToolCall>? ToolCalls,
    string? ToolCallId,
    string? ModelName,
    DateTimeOffset CreatedAt);

public sealed record ChatMessageAppend(
    ChatRole Role,
    string Content,
    string? ToolCallId = null,
    IReadOnlyList<ToolCall>? ToolCalls = null,
    string? ReasoningContent = null,
    string? ModelName = null,
    int? PromptTokens = null,
    int? CompletionTokens = null);

public interface IConversationStore
{
    Task<ConversationRecord?> GetAsync(Guid conversationId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ConversationRecord>> ListAsync(
        Guid homeId,
        int limit,
        CancellationToken cancellationToken = default);

    Task<ConversationRecord> CreateAsync(
        Guid homeId,
        Guid? memberId,
        string title,
        Guid? modelConfigId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatMessageRecord>> GetMessagesAsync(
        Guid conversationId,
        int limit,
        CancellationToken cancellationToken = default);

    Task<ChatMessageRecord> AppendMessageAsync(
        Guid conversationId,
        ChatMessageAppend message,
        CancellationToken cancellationToken = default);

    Task UpdateSummaryAsync(
        Guid conversationId,
        string summary,
        int summarizedThroughSeq,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid conversationId, CancellationToken cancellationToken = default);
}

public sealed record ContextBuildOptions(
    int MaxHistoryMessages = 12,
    int MaxContextTokens = 12_000,
    int MaxToolResultCharacters = 2_000,
    int MaxSummaryTokens = 800);

public sealed record BuiltContext(
    IReadOnlyList<ChatMessageDto> Messages,
    int EstimatedTokens,
    bool Truncated,
    bool SummaryIncluded);

public interface IContextBuilder
{
    BuiltContext Build(
        ConversationRecord conversation,
        IReadOnlyList<ChatMessageRecord> history,
        string? homeContext = null,
        IReadOnlyList<string>? preferenceLines = null,
        ContextBuildOptions? options = null,
        IReadOnlyList<string>? memoryLines = null);
}

public interface ITokenEstimator
{
    int Estimate(string text);
}

public interface IConversationSummarizer
{
    Task<string?> SummarizeAsync(
        IReadOnlyList<ChatMessageRecord> messages,
        CancellationToken cancellationToken = default);
}
