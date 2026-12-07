using System.Text.Json;
using System.Text.Json.Serialization;
using HomeAI.Ai.Agent;
using HomeAI.Ai.Decision;
using HomeAI.Ai.Models;
using HomeAI.Domain.Entities;
using HomeAI.Domain.Enums;
using HomeAI.Infrastructure.Persistence;
using HomeAI.Shared.Results;
using HomeAI.Shared.Time;
using Microsoft.EntityFrameworkCore;

namespace HomeAI.Infrastructure.Persistence.Conversations;

public sealed class ToolInvocationStore : IToolInvocationStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly HomeAIDbContext _db;
    private readonly IClock _clock;

    public ToolInvocationStore(HomeAIDbContext db, IClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task RecordAsync(
        Guid? conversationId,
        Guid? chatMessageId,
        ToolCallRecord record,
        VerificationReport verification,
        string? correlationId,
        CancellationToken cancellationToken = default)
    {
        _db.ToolInvocations.Add(new ToolInvocation
        {
            ConversationId = conversationId,
            ChatMessageId = chatMessageId,
            ToolCallId = record.ToolCallId,
            ToolName = record.ToolName,
            ArgumentsJson = record.ArgumentsJson,
            ResultJson = JsonSerializer.Serialize(new
            {
                result = record.Result,
                verification
            }, JsonOptions),
            Status = MapStatus(record.Result),
            ErrorCode = record.Result.Error?.Code,
            DurationMs = record.DurationMs,
            CorrelationId = correlationId,
            CreatedAt = _clock.UtcNow
        });

        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ToolInvocationRecord>> ListAsync(
        Guid? conversationId,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var query = _db.ToolInvocations.AsNoTracking();

        if (conversationId is { } id)
        {
            query = query.Where(invocation => invocation.ConversationId == id);
        }

        var entities = await query.ToListAsync(cancellationToken);

        // SQLite 不支持 DateTimeOffset ORDER BY，客户端排序。
        return entities
            .OrderByDescending(invocation => invocation.CreatedAt)
            .Take(Math.Clamp(limit, 1, 200))
            .Select(invocation => new ToolInvocationRecord(
                invocation.Id,
                invocation.ConversationId,
                invocation.ToolCallId,
                invocation.ToolName,
                invocation.ArgumentsJson,
                invocation.ResultJson,
                invocation.Status.ToString(),
                invocation.ErrorCode,
                invocation.DurationMs,
                invocation.CorrelationId,
                invocation.CreatedAt))
            .ToList();
    }

    private static ToolInvocationStatus MapStatus(ToolCallResult result)
    {
        if (result.Error?.Code == ErrorCodes.SafetyConfirmationRequired)
        {
            return ToolInvocationStatus.Rejected;
        }

        if (result.Error?.Code == ErrorCodes.ToolTimeout)
        {
            return ToolInvocationStatus.Timeout;
        }

        if (result.Error?.Code == ErrorCodes.AiCancelled)
        {
            return ToolInvocationStatus.Cancelled;
        }

        return result.Ok ? ToolInvocationStatus.Succeeded : ToolInvocationStatus.Failed;
    }
}
