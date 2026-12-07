using System.Text;
using HomeAI.Ai.Abstractions;
using HomeAI.Ai.Models;
using HomeAI.Domain.Enums;

namespace HomeAI.Ai.Conversations;

public sealed class ModelConversationSummarizer : IConversationSummarizer
{
    private const int MaxMessages = 20;
    private const int MaxCharactersPerMessage = 300;

    private readonly IChatModelProviderFactory _providerFactory;

    public ModelConversationSummarizer(IChatModelProviderFactory providerFactory)
    {
        _providerFactory = providerFactory;
    }

    public async Task<string?> SummarizeAsync(
        IReadOnlyList<ChatMessageRecord> messages,
        CancellationToken cancellationToken = default)
    {
        if (messages.Count == 0)
        {
            return null;
        }

        var transcript = new StringBuilder();

        foreach (var message in messages.TakeLast(MaxMessages))
        {
            var content = message.Content.Length <= MaxCharactersPerMessage
                ? message.Content
                : message.Content[..MaxCharactersPerMessage] + "…";

            transcript.AppendLine($"{message.Role}: {content}");
        }

        var request = new ChatRequest(
            string.Empty,
            [
                new ChatMessageDto(
                    ChatRole.System,
                    "请将以下家庭对话压缩为不超过 300 字的事实摘要，保留用户偏好、已执行操作与未完成事项；不要编造。"),
                new ChatMessageDto(ChatRole.User, transcript.ToString())
            ],
            MaxTokens: 400,
            Thinking: ThinkingMode.Disabled);

        var provider = await _providerFactory.CreateAsync(modelConfigId: null, cancellationToken);
        var summary = new StringBuilder();

        await foreach (var streamEvent in provider.StreamAsync(request, cancellationToken))
        {
            switch (streamEvent)
            {
                case ChatStreamEvent.ContentDelta delta:
                    summary.Append(delta.Text);
                    break;
                case ChatStreamEvent.Failed:
                    return null;
            }
        }

        var text = summary.ToString().Trim();
        return text.Length == 0 ? null : text;
    }
}
