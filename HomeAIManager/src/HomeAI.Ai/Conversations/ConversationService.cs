using HomeAI.Ai.Models;
using HomeAI.Domain.Enums;
using HomeAI.Shared.Time;
using Microsoft.Extensions.Logging;

namespace HomeAI.Ai.Conversations;

public sealed class ConversationService
{
    private const int SummaryTriggerMessages = 24;
    private const int SummaryBatchSize = 20;

    private readonly IConversationStore _store;
    private readonly IContextBuilder _contextBuilder;
    private readonly IConversationSummarizer _summarizer;
    private readonly IClock _clock;
    private readonly ILogger<ConversationService> _logger;

    public ConversationService(
        IConversationStore store,
        IContextBuilder contextBuilder,
        IConversationSummarizer summarizer,
        IClock clock,
        ILogger<ConversationService> logger)
    {
        _store = store;
        _contextBuilder = contextBuilder;
        _summarizer = summarizer;
        _clock = clock;
        _logger = logger;
    }

    public Task<ConversationRecord?> GetAsync(Guid conversationId, CancellationToken cancellationToken = default)
        => _store.GetAsync(conversationId, cancellationToken);

    public Task<IReadOnlyList<ConversationRecord>> ListAsync(
        Guid homeId,
        int limit = 20,
        CancellationToken cancellationToken = default)
        => _store.ListAsync(homeId, limit, cancellationToken);

    public Task<ConversationRecord> CreateAsync(
        Guid homeId,
        Guid? memberId,
        Guid? modelConfigId,
        string? firstUserMessage,
        CancellationToken cancellationToken = default)
    {
        var title = BuildTitle(firstUserMessage);
        return _store.CreateAsync(homeId, memberId, title, modelConfigId, cancellationToken);
    }

    public async Task<ChatMessageRecord> AppendAsync(
        Guid conversationId,
        ChatMessageAppend message,
        CancellationToken cancellationToken = default)
    {
        var record = await _store.AppendMessageAsync(conversationId, message, cancellationToken);
        await TrySummarizeAsync(conversationId, cancellationToken);
        return record;
    }

    public async Task<BuiltContext> BuildContextAsync(
        Guid conversationId,
        string? homeContext = null,
        IReadOnlyList<string>? preferenceLines = null,
        IReadOnlyList<string>? memoryLines = null,
        CancellationToken cancellationToken = default)
    {
        var conversation = await _store.GetAsync(conversationId, cancellationToken)
            ?? throw new InvalidOperationException($"会话不存在：{conversationId}");

        var history = await _store.GetMessagesAsync(conversationId, 50, cancellationToken);

        return _contextBuilder.Build(
            conversation,
            history,
            homeContext,
            preferenceLines,
            memoryLines: memoryLines);
    }

    private async Task TrySummarizeAsync(Guid conversationId, CancellationToken cancellationToken)
    {
        var conversation = await _store.GetAsync(conversationId, cancellationToken);

        if (conversation is null
            || conversation.MessageCount < SummaryTriggerMessages
            || conversation.MessageCount - conversation.SummarizedThroughSeq < SummaryTriggerMessages / 2)
        {
            return;
        }

        try
        {
            var messages = await _store.GetMessagesAsync(conversationId, SummaryBatchSize, cancellationToken);
            var summary = await _summarizer.SummarizeAsync(messages, cancellationToken);

            if (!string.IsNullOrWhiteSpace(summary))
            {
                var throughSeq = messages.Count == 0 ? conversation.SummarizedThroughSeq : messages[^1].Seq;
                await _store.UpdateSummaryAsync(conversationId, summary, throughSeq, cancellationToken);
            }
        }
        catch (Exception exception)
        {
            // 摘要失败不阻塞对话，下次再试。
            _logger.LogWarning(exception, "会话摘要失败 {ConversationId}", conversationId);
        }
    }

    private static string BuildTitle(string? firstUserMessage)
    {
        if (string.IsNullOrWhiteSpace(firstUserMessage))
        {
            return "新会话";
        }

        var normalized = firstUserMessage.Trim().ReplaceLineEndings(" ");
        return normalized.Length <= 40 ? normalized : normalized[..40];
    }
}
