using HomeAI.Ai.Conversations;
using HomeAI.Ai.Decision;
using HomeAI.Infrastructure.Persistence;
using HomeAI.Shared.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HomeAI.Api.Endpoints;

public static class DecisionEndpoints
{
    public static IEndpointRouteBuilder MapDecisionEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/tool-invocations", GetToolInvocationsAsync);
        app.MapGet("/api/suggestions", GetSuggestionsAsync);
        app.MapPost("/api/suggestions/{suggestionId}/dismiss", DismissSuggestion);
        app.MapGet("/api/conversations/{conversationId:guid}/timeline", GetTimelineAsync);
        return app;
    }

    private static async Task<IResult> GetTimelineAsync(
        Guid conversationId,
        IConversationStore conversations,
        IToolInvocationStore toolInvocations,
        HomeAIDbContext db,
        CancellationToken cancellationToken)
    {
        var conversation = await conversations.GetAsync(conversationId, cancellationToken)
            ?? throw new NotFoundException($"会话不存在：{conversationId}");

        var messages = await conversations.GetMessagesAsync(conversationId, 200, cancellationToken);
        var invocations = await toolInvocations.ListAsync(conversationId, 200, cancellationToken);

        string? modelName = null;

        if (conversation.ModelConfigId is { } modelConfigId)
        {
            modelName = await db.AiModelConfigs
                .AsNoTracking()
                .Where(model => model.Id == modelConfigId)
                .Select(model => model.Name)
                .FirstOrDefaultAsync(cancellationToken);
        }

        return Results.Ok(new
        {
            conversation = new
            {
                conversation.Id,
                conversation.Title,
                conversation.ModelConfigId,
                ModelName = modelName,
                conversation.MessageCount,
                HasSummary = !string.IsNullOrWhiteSpace(conversation.Summary),
                conversation.CreatedAt,
                conversation.UpdatedAt
            },
            context = new
            {
                HistoryMessages = messages.Count,
                SummaryIncluded = !string.IsNullOrWhiteSpace(conversation.Summary),
                ModelName = modelName
            },
            messages = messages.Select(message => new
            {
                message.Id,
                message.Seq,
                Role = message.Role.ToString(),
                message.Content,
                message.ReasoningContent,
                message.ToolCalls,
                message.ToolCallId,
                message.ModelName,
                message.CreatedAt
            }),
            invocations,
            summary = new
            {
                ToolCalls = invocations.Count,
                Failures = invocations.Count(invocation => invocation.Status != "Succeeded"),
                TotalDurationMs = invocations.Sum(invocation => invocation.DurationMs)
            }
        });
    }

    private static async Task<IResult> GetToolInvocationsAsync(
        Guid? conversationId,
        int? limit,
        IToolInvocationStore store,
        CancellationToken cancellationToken)
        => Results.Ok(await store.ListAsync(conversationId, limit ?? 100, cancellationToken));

    private static async Task<IResult> GetSuggestionsAsync(
        Guid homeId,
        SuggestionService suggestions,
        CancellationToken cancellationToken)
        => Results.Ok(await suggestions.GetAsync(homeId, cancellationToken));

    private static IResult DismissSuggestion(
        string suggestionId,
        Guid homeId,
        SuggestionService suggestions)
    {
        suggestions.Dismiss(homeId, suggestionId);
        return Results.NoContent();
    }
}
