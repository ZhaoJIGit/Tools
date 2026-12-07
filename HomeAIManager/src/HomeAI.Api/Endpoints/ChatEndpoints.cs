using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using HomeAI.Ai.Abstractions;
using HomeAI.Ai.Agent;
using HomeAI.Ai.Conversations;
using HomeAI.Ai.Decision;
using HomeAI.Ai.Models;
using HomeAI.Domain.Enums;
using HomeAI.HomeState.Abstractions;
using HomeAI.HomeState.Prompting;
using HomeAI.Infrastructure.Persistence;
using HomeAI.Shared.Exceptions;
using HomeAI.Shared.Results;
using Microsoft.EntityFrameworkCore;

namespace HomeAI.Api.Endpoints;

public sealed record ChatStreamRequest(
    Guid HomeId,
    string Content,
    Guid? ConversationId = null,
    Guid? ModelConfigId = null,
    Guid? MemberId = null);

public static class ChatEndpoints
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static IEndpointRouteBuilder MapChatEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/chat");

        group.MapPost("/messages/stream", StreamAsync);
        group.MapGet("/conversations", GetConversationsAsync);
        group.MapGet("/conversations/{conversationId:guid}", GetConversationAsync);
        group.MapGet("/conversations/{conversationId:guid}/messages", GetMessagesAsync);
        group.MapDelete("/conversations/{conversationId:guid}", DeleteConversationAsync);

        return app;
    }

    private static async Task StreamAsync(
        ChatStreamRequest request,
        HttpContext httpContext,
        ConversationService conversations,
        IAgentOrchestrator orchestrator,
        IConversationStore store,
        IExecutionVerifier verifier,
        IToolInvocationStore toolInvocations,
        IHomeStatusProvider homeStatus,
        IUserPreferenceService preferences,
        IMemoryService memories,
        HomeAIDbContext db,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Content))
        {
            throw new ValidationException("消息内容不能为空");
        }

        var conversation = request.ConversationId is { } conversationId
            ? await conversations.GetAsync(conversationId, cancellationToken)
                ?? throw new NotFoundException($"会话不存在：{conversationId}")
            : await conversations.CreateAsync(
                request.HomeId,
                request.MemberId,
                request.ModelConfigId,
                request.Content,
                cancellationToken);

        await conversations.AppendAsync(
            conversation.Id,
            new ChatMessageAppend(ChatRole.User, request.Content),
            cancellationToken);

        var snapshot = await homeStatus.GetAsync(conversation.HomeId, cancellationToken);
        var homeContext = PromptTextFormatter.FormatHome(snapshot);
        var preferenceLines = await preferences.GetPromptLinesAsync(
            conversation.HomeId,
            conversation.MemberId,
            cancellationToken);
        var memoryLines = await memories.GetPromptLinesAsync(
            conversation.HomeId,
            conversation.MemberId,
            5,
            cancellationToken);

        var context = await conversations.BuildContextAsync(
            conversation.Id,
            homeContext,
            preferenceLines,
            memoryLines,
            cancellationToken);

        httpContext.Response.ContentType = "text/event-stream; charset=utf-8";
        httpContext.Response.Headers.CacheControl = "no-cache";
        httpContext.Response.Headers.Connection = "keep-alive";
        await httpContext.Response.StartAsync(cancellationToken);

        var turnRequest = new AgentTurnRequest(
            new ChatRequest(string.Empty, context.Messages, Thinking: null),
            new ToolContext(
                conversation.HomeId,
                conversation.Id,
                Actor: ActorType.User,
                CorrelationId: httpContext.TraceIdentifier),
            request.ModelConfigId ?? conversation.ModelConfigId);

        var finalText = new StringBuilder();
        var verificationSummaries = new List<string>();
        var persisted = false;

        try
        {
            await foreach (var agentEvent in orchestrator.RunAsync(turnRequest, cancellationToken))
            {
                switch (agentEvent)
            {
                case AgentEvent.ContentDelta delta:
                    finalText.Append(delta.Text);
                    await WriteEventAsync(httpContext, new { type = "delta", text = delta.Text }, cancellationToken);
                    break;

                case AgentEvent.ReasoningDelta:
                    await WriteEventAsync(httpContext, new { type = "reasoning" }, cancellationToken);
                    break;

                case AgentEvent.ToolCallStarted started:
                    await WriteEventAsync(httpContext, new
                    {
                        type = "tool_call",
                        toolCallId = started.ToolCallId,
                        toolName = started.ToolName,
                        arguments = started.ArgumentsJson
                    }, cancellationToken);
                    break;

                case AgentEvent.ToolCallCompleted completed:
                {
                    var verification = verifier.Verify(completed.Record);

                    try
                    {
                        await toolInvocations.RecordAsync(
                            conversation.Id,
                            null,
                            completed.Record,
                            verification,
                            httpContext.TraceIdentifier,
                            cancellationToken);
                    }
                    catch
                    {
                        // 工具记录失败不影响对话主流程。
                    }

                    await WriteEventAsync(httpContext, new
                    {
                        type = "tool_result",
                        toolCallId = completed.Record.ToolCallId,
                        toolName = completed.Record.ToolName,
                        ok = completed.Record.Result.Ok,
                        errorCode = completed.Record.Result.Error?.Code,
                        errorMessage = completed.Record.Result.Error?.Message,
                        durationMs = completed.Record.DurationMs,
                        verified = verification.Verified,
                        verificationSummary = verification.HasMismatches ? verification.ToSummary() : null
                    }, cancellationToken);

                    if (verification.HasMismatches)
                    {
                        verificationSummaries.Add(verification.ToSummary());

                        await WriteEventAsync(httpContext, new
                        {
                            type = "verification",
                            verified = false,
                            summary = verification.ToSummary(),
                            mismatches = verification.Mismatches
                        }, cancellationToken);
                    }

                    break;
                }

                case AgentEvent.ConfirmationRequired confirmation:
                    await WriteEventAsync(httpContext, new
                    {
                        type = "confirmation_required",
                        token = confirmation.Token,
                        summary = confirmation.Summary,
                        expiresAt = confirmation.ExpiresAt,
                        toolName = confirmation.ToolName,
                        arguments = confirmation.ArgumentsJson
                    }, cancellationToken);
                    break;

                case AgentEvent.Completed completed:
                {
                    var modelConfigId = request.ModelConfigId ?? conversation.ModelConfigId;
                    var modelName = modelConfigId is { } configId
                        ? await db.AiModelConfigs
                            .AsNoTracking()
                            .Where(model => model.Id == configId)
                            .Select(model => model.Name)
                            .FirstOrDefaultAsync(cancellationToken)
                        : null;

                    var assistant = await conversations.AppendAsync(
                        conversation.Id,
                        new ChatMessageAppend(
                            ChatRole.Assistant,
                            completed.Result.FinalText,
                            ModelName: modelName,
                            PromptTokens: completed.Result.Usage?.PromptTokens,
                            CompletionTokens: completed.Result.Usage?.CompletionTokens),
                        cancellationToken);

                    persisted = true;

                    await WriteEventAsync(httpContext, new
                    {
                        type = "done",
                        conversationId = conversation.Id,
                        messageId = assistant.Id,
                        content = completed.Result.FinalText,
                        iterations = completed.Result.Iterations,
                        promptTokens = completed.Result.Usage?.PromptTokens,
                        completionTokens = completed.Result.Usage?.CompletionTokens
                    }, cancellationToken);
                    break;
                }

                case AgentEvent.Failed failed:
                    await WriteEventAsync(httpContext, new
                    {
                        type = "error",
                        code = failed.Code,
                        message = failed.Message,
                        retryable = failed.Retryable
                    }, cancellationToken);
                    break;
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }
        catch (ProviderException exception)
        {
            loggerFactory.CreateLogger("HomeAI.Chat").LogWarning(
                exception,
                "模型请求失败 {Code}",
                exception.Code);

            await TryWriteStreamErrorAsync(
                httpContext,
                exception.Code,
                exception.Message,
                exception.Retryable,
                cancellationToken);
        }
        catch (AppException exception)
        {
            loggerFactory.CreateLogger("HomeAI.Chat").LogWarning(
                exception,
                "对话流处理失败 {Code}",
                exception.Code);

            await TryWriteStreamErrorAsync(
                httpContext,
                exception.Code,
                exception.Message,
                retryable: false,
                cancellationToken);
        }
        catch (Exception exception)
        {
            loggerFactory.CreateLogger("HomeAI.Chat").LogError(
                exception,
                "对话流出现未处理异常");

            await TryWriteStreamErrorAsync(
                httpContext,
                ErrorCodes.InternalError,
                "模型请求失败，请稍后重试",
                retryable: true,
                cancellationToken);
        }

        if (!persisted && finalText.Length > 0)
        {
            await conversations.AppendAsync(
                conversation.Id,
                new ChatMessageAppend(ChatRole.Assistant, finalText.ToString()),
                cancellationToken);
        }

        if (verificationSummaries.Count > 0)
        {
            await conversations.AppendAsync(
                conversation.Id,
                new ChatMessageAppend(
                    ChatRole.Assistant,
                    "执行验证：\n" + string.Join("\n", verificationSummaries.Distinct(StringComparer.Ordinal))),
                cancellationToken);
        }

        await httpContext.Response.CompleteAsync();
    }

    private static async Task TryWriteStreamErrorAsync(
        HttpContext httpContext,
        string code,
        string message,
        bool retryable,
        CancellationToken cancellationToken)
    {
        try
        {
            await WriteEventAsync(
                httpContext,
                new { type = "error", code, message, retryable },
                cancellationToken);
        }
        catch
        {
            // 客户端可能已断开；错误事件写入失败时不再抛出。
        }
    }

    private static async Task<IResult> GetConversationsAsync(
        Guid homeId,
        ConversationService conversations,
        CancellationToken cancellationToken)
    {
        var list = await conversations.ListAsync(homeId, 20, cancellationToken);
        return Results.Ok(list);
    }

    private static async Task<IResult> GetConversationAsync(
        Guid conversationId,
        ConversationService conversations,
        CancellationToken cancellationToken)
    {
        var conversation = await conversations.GetAsync(conversationId, cancellationToken)
            ?? throw new NotFoundException($"会话不存在：{conversationId}");

        return Results.Ok(conversation);
    }

    private static async Task<IResult> GetMessagesAsync(
        Guid conversationId,
        IConversationStore store,
        CancellationToken cancellationToken)
    {
        var messages = await store.GetMessagesAsync(conversationId, 100, cancellationToken);

        return Results.Ok(messages.Select(message => new
        {
            id = message.Id,
            seq = message.Seq,
            role = message.Role,
            content = message.Content,
            toolCalls = message.ToolCalls,
            toolCallId = message.ToolCallId,
            createdAt = message.CreatedAt
        }));
    }

    private static async Task<IResult> DeleteConversationAsync(
        Guid conversationId,
        IConversationStore store,
        CancellationToken cancellationToken)
    {
        await store.DeleteAsync(conversationId, cancellationToken);
        return Results.NoContent();
    }

    private static async Task WriteEventAsync(
        HttpContext context,
        object payload,
        CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(payload, JsonOptions);
        await context.Response.WriteAsync($"data: {json}\n\n", cancellationToken);
        await context.Response.Body.FlushAsync(cancellationToken);
    }
}
