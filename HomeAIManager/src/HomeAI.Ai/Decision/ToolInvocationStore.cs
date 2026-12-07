using HomeAI.Ai.Agent;

namespace HomeAI.Ai.Decision;

public sealed record ToolInvocationRecord(
    Guid Id,
    Guid? ConversationId,
    string ToolCallId,
    string ToolName,
    string ArgumentsJson,
    string ResultJson,
    string Status,
    string? ErrorCode,
    int DurationMs,
    string? CorrelationId,
    DateTimeOffset CreatedAt);

public interface IToolInvocationStore
{
    Task RecordAsync(
        Guid? conversationId,
        Guid? chatMessageId,
        ToolCallRecord record,
        VerificationReport verification,
        string? correlationId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ToolInvocationRecord>> ListAsync(
        Guid? conversationId,
        int limit,
        CancellationToken cancellationToken = default);
}
