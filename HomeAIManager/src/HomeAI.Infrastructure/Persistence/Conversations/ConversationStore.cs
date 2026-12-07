using System.Text.Json;
using HomeAI.Ai.Conversations;
using HomeAI.Ai.Models;
using HomeAI.Domain.Entities;
using HomeAI.Domain.Enums;
using HomeAI.Infrastructure.Persistence;
using HomeAI.Shared.Time;
using Microsoft.EntityFrameworkCore;

namespace HomeAI.Infrastructure.Persistence.Conversations;

public sealed class ConversationStore : IConversationStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HomeAIDbContext _db;
    private readonly IClock _clock;

    public ConversationStore(HomeAIDbContext db, IClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<ConversationRecord?> GetAsync(
        Guid conversationId,
        CancellationToken cancellationToken = default)
    {
        var entity = await _db.Conversations
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == conversationId, cancellationToken);

        return entity is null ? null : Map(entity);
    }

    public async Task<IReadOnlyList<ConversationRecord>> ListAsync(
        Guid homeId,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var entities = await _db.Conversations
            .AsNoTracking()
            .Where(x => x.HomeId == homeId)
            .ToListAsync(cancellationToken);

        // SQLite 不支持 DateTimeOffset 的 ORDER BY；家庭会话量很小，客户端排序更可靠。
        return entities
            .OrderByDescending(x => x.UpdatedAt)
            .Take(Math.Clamp(limit, 1, 100))
            .Select(Map)
            .ToList();
    }

    public async Task<ConversationRecord> CreateAsync(
        Guid homeId,
        Guid? memberId,
        string title,
        Guid? modelConfigId,
        CancellationToken cancellationToken = default)
    {
        var entity = new Conversation
        {
            HomeId = homeId,
            MemberId = memberId,
            Title = title,
            ModelConfigId = modelConfigId
        };

        _db.Conversations.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);
        return Map(entity);
    }

    public async Task<IReadOnlyList<ChatMessageRecord>> GetMessagesAsync(
        Guid conversationId,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var effectiveLimit = Math.Clamp(limit, 1, 200);

        var entities = await _db.ChatMessages
            .AsNoTracking()
            .Where(x => x.ConversationId == conversationId)
            .OrderByDescending(x => x.Seq)
            .Take(effectiveLimit)
            .ToListAsync(cancellationToken);

        entities.Reverse();
        return entities.Select(Map).ToList();
    }

    public async Task<ChatMessageRecord> AppendMessageAsync(
        Guid conversationId,
        ChatMessageAppend message,
        CancellationToken cancellationToken = default)
    {
        var conversation = await _db.Conversations
            .FirstOrDefaultAsync(x => x.Id == conversationId, cancellationToken)
            ?? throw new InvalidOperationException($"会话不存在：{conversationId}");

        var seq = conversation.MessageCount + 1;
        var entity = new ChatMessage
        {
            ConversationId = conversationId,
            Seq = seq,
            Role = message.Role,
            Content = message.Content,
            ReasoningContent = message.ReasoningContent,
            ToolCallsJson = message.ToolCalls is { Count: > 0 }
                ? JsonSerializer.Serialize(message.ToolCalls, JsonOptions)
                : null,
            ToolCallId = message.ToolCallId,
            ModelName = message.ModelName,
            PromptTokens = message.PromptTokens,
            CompletionTokens = message.CompletionTokens,
            CreatedAt = _clock.UtcNow
        };

        conversation.MessageCount = seq;
        _db.ChatMessages.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);
        return Map(entity);
    }

    public async Task UpdateSummaryAsync(
        Guid conversationId,
        string summary,
        int summarizedThroughSeq,
        CancellationToken cancellationToken = default)
    {
        var conversation = await _db.Conversations
            .FirstOrDefaultAsync(x => x.Id == conversationId, cancellationToken)
            ?? throw new InvalidOperationException($"会话不存在：{conversationId}");

        conversation.Summary = summary;
        conversation.SummarizedThroughSeq = summarizedThroughSeq;
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(Guid conversationId, CancellationToken cancellationToken = default)
    {
        var conversation = await _db.Conversations
            .FirstOrDefaultAsync(x => x.Id == conversationId, cancellationToken)
            ?? throw new InvalidOperationException($"会话不存在：{conversationId}");

        _db.Conversations.Remove(conversation);
        await _db.SaveChangesAsync(cancellationToken);
    }

    private static ConversationRecord Map(Conversation entity)
        => new(
            entity.Id,
            entity.HomeId,
            entity.MemberId,
            entity.Title,
            entity.ModelConfigId,
            entity.MessageCount,
            entity.Summary,
            entity.SummarizedThroughSeq,
            entity.CreatedAt,
            entity.UpdatedAt);

    private static ChatMessageRecord Map(ChatMessage entity)
        => new(
            entity.Id,
            entity.ConversationId,
            entity.Seq,
            entity.Role,
            entity.Content,
            entity.ReasoningContent,
            DeserializeToolCalls(entity.ToolCallsJson),
            entity.ToolCallId,
            entity.ModelName,
            entity.CreatedAt);

    private static IReadOnlyList<ToolCall>? DeserializeToolCalls(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<List<ToolCall>>(json, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
