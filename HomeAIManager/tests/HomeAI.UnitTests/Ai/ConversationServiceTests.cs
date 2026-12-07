using HomeAI.Ai.Conversations;
using HomeAI.Domain.Enums;
using HomeAI.Shared.Time;
using HomeAI.TestSupport;

namespace HomeAI.UnitTests.Ai;

public sealed class ConversationServiceTests
{
    [Fact]
    public async Task Creates_title_and_triggers_summary_after_threshold()
    {
        var ct = TestContext.Current.CancellationToken;
        var store = new InMemoryConversationStore();
        var summarizer = new RecordingSummarizer();
        var service = new ConversationService(
            store,
            new ContextBuilder(new TokenEstimator()),
            summarizer,
            new FakeClock(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ConversationService>.Instance);

        var conversation = await service.CreateAsync(
            Guid.NewGuid(),
            null,
            null,
            "请帮我把客厅的灯调暗一点，然后打开观影模式",
            ct);

        Assert.StartsWith("请帮我把客厅的灯调暗一点", conversation.Title, StringComparison.Ordinal);

        for (var index = 0; index < 24; index++)
        {
            await service.AppendAsync(
                conversation.Id,
                new ChatMessageAppend(ChatRole.User, $"第 {index} 条消息"),
                ct);
        }

        Assert.Equal(1, summarizer.Calls);
        Assert.NotNull(store.Summary);
    }

    private sealed class RecordingSummarizer : IConversationSummarizer
    {
        public int Calls { get; private set; }

        public Task<string?> SummarizeAsync(
            IReadOnlyList<ChatMessageRecord> messages,
            CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult<string?>("摘要");
        }
    }

    private sealed class InMemoryConversationStore : IConversationStore
    {
        private readonly Dictionary<Guid, ConversationRecord> _conversations = new();
        private readonly Dictionary<Guid, List<ChatMessageRecord>> _messages = new();

        public string? Summary { get; private set; }

        public Task<ConversationRecord?> GetAsync(Guid conversationId, CancellationToken cancellationToken = default)
            => Task.FromResult(_conversations.GetValueOrDefault(conversationId));

        public Task<IReadOnlyList<ConversationRecord>> ListAsync(
            Guid homeId,
            int limit,
            CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ConversationRecord>>(
                _conversations.Values.Where(item => item.HomeId == homeId).Take(limit).ToList());

        public Task<ConversationRecord> CreateAsync(
            Guid homeId,
            Guid? memberId,
            string title,
            Guid? modelConfigId,
            CancellationToken cancellationToken = default)
        {
            var record = new ConversationRecord(
                Guid.NewGuid(), homeId, memberId, title, modelConfigId, 0, null, 0,
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
            _conversations[record.Id] = record;
            _messages[record.Id] = [];
            return Task.FromResult(record);
        }

        public Task<IReadOnlyList<ChatMessageRecord>> GetMessagesAsync(
            Guid conversationId,
            int limit,
            CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ChatMessageRecord>>(
                _messages.GetValueOrDefault(conversationId)?.TakeLast(limit).ToList() ?? []);

        public Task<ChatMessageRecord> AppendMessageAsync(
            Guid conversationId,
            ChatMessageAppend message,
            CancellationToken cancellationToken = default)
        {
            var conversation = _conversations[conversationId];
            var list = _messages[conversationId];
            var seq = conversation.MessageCount + 1;
            var record = new ChatMessageRecord(
                Guid.NewGuid(), conversationId, seq, message.Role, message.Content,
                message.ReasoningContent, message.ToolCalls, message.ToolCallId,
                message.ModelName, DateTimeOffset.UtcNow);

            list.Add(record);
            _conversations[conversationId] = conversation with { MessageCount = seq };
            return Task.FromResult(record);
        }

        public Task UpdateSummaryAsync(
            Guid conversationId,
            string summary,
            int summarizedThroughSeq,
            CancellationToken cancellationToken = default)
        {
            Summary = summary;
            var conversation = _conversations[conversationId];
            _conversations[conversationId] = conversation with
            {
                Summary = summary,
                SummarizedThroughSeq = summarizedThroughSeq
            };
            return Task.CompletedTask;
        }

        public Task DeleteAsync(Guid conversationId, CancellationToken cancellationToken = default)
        {
            _conversations.Remove(conversationId);
            _messages.Remove(conversationId);
            return Task.CompletedTask;
        }
    }
}
