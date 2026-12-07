using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using HomeAI.Ai.Abstractions;
using HomeAI.Ai.Models;
using HomeAI.Ai.Tools;
using HomeAI.Domain.Enums;
using HomeAI.Shared.Exceptions;
using HomeAI.Shared.Results;
using Microsoft.Extensions.Logging;

namespace HomeAI.Ai.Agent;

public interface IAgentOrchestrator
{
    IAsyncEnumerable<AgentEvent> RunAsync(
        AgentTurnRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// 多轮工具调用循环：模型输出 → 工具执行 → 结果回填 → 继续或收尾。
/// </summary>
public sealed class AgentOrchestrator : IAgentOrchestrator
{
    private readonly IChatModelProviderFactory _providerFactory;
    private readonly IToolRegistry _toolRegistry;
    private readonly ConfirmationService _confirmations;
    private readonly ILogger<AgentOrchestrator> _logger;

    public AgentOrchestrator(
        IChatModelProviderFactory providerFactory,
        IToolRegistry toolRegistry,
        ConfirmationService confirmations,
        ILogger<AgentOrchestrator> logger)
    {
        _providerFactory = providerFactory;
        _toolRegistry = toolRegistry;
        _confirmations = confirmations;
        _logger = logger;
    }

    public async IAsyncEnumerable<AgentEvent> RunAsync(
        AgentTurnRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var options = request.EffectiveOptions;
        var messages = request.ChatRequest.Messages.ToList();
        var records = new List<ToolCallRecord>();
        var planGuard = new PlanGuard();
        var toolCallCache = new Dictionary<string, ToolCallResult>(StringComparer.Ordinal);
        var finalText = new StringBuilder();
        var totalToolCalls = 0;
        ChatUsage? totalUsage = null;
        ChatFinishReason? lastFinish = null;
        var completed = false;

        IChatModelProvider? provider = null;
        Exception? creationError = null;

        try
        {
            provider = await _providerFactory.CreateAsync(request.ModelConfigId, cancellationToken);
        }
        catch (Exception exception)
        {
            creationError = exception;
        }

        if (creationError is not null)
        {
            yield return ToFailure(creationError);
            yield break;
        }

        var toolDefinitions = provider!.Capabilities.SupportsToolCalling
            ? _toolRegistry.Definitions
            : null;

        for (var iteration = 1; iteration <= Math.Max(1, options.MaxIterations); iteration++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var turnRequest = request.ChatRequest with
            {
                Messages = messages,
                Tools = toolDefinitions is { Count: > 0 } ? toolDefinitions : null
            };

            var assistantText = new StringBuilder();
            var collector = new ToolCallCollector();
            IReadOnlyList<ToolCall> toolCalls = [];
            var turnFailed = false;
            ChatUsage? turnUsage = null;

            await foreach (var streamEvent in provider.StreamAsync(turnRequest, cancellationToken))
            {
                switch (streamEvent)
                {
                    case ChatStreamEvent.ContentDelta delta:
                        assistantText.Append(delta.Text);
                        yield return new AgentEvent.ContentDelta(delta.Text);
                        break;

                    case ChatStreamEvent.ReasoningDelta delta:
                        yield return new AgentEvent.ReasoningDelta(delta.Text);
                        break;

                    case ChatStreamEvent.ToolCallDelta delta:
                        collector.Apply(delta);
                        break;

                    case ChatStreamEvent.ToolCallsCompleted completedCalls:
                        toolCalls = completedCalls.Calls;
                        break;

                    case ChatStreamEvent.Completed completion:
                        turnUsage = completion.Usage;
                        lastFinish = completion.FinishReason;
                        break;

                    case ChatStreamEvent.Failed failure:
                        turnFailed = true;
                        yield return new AgentEvent.Failed(
                            failure.Code,
                            failure.Message,
                            failure.Retryable);
                        break;
                }
            }

            if (turnFailed)
            {
                yield break;
            }

            if (toolCalls.Count == 0 && collector.Count > 0)
            {
                toolCalls = collector.Build();
            }

            totalUsage = AddUsage(totalUsage, turnUsage);
            finalText.Append(assistantText);

            if (toolCalls.Count == 0)
            {
                completed = true;
                yield return new AgentEvent.Completed(new AgentTurnResult(
                    finalText.ToString(),
                    records,
                    iteration,
                    totalUsage));
                yield break;
            }

            if (toolCalls.Count > options.MaxToolCallsPerTurn)
            {
                yield return new AgentEvent.Failed(
                    ErrorCodes.AiIterationLimit,
                    $"单轮工具调用超过上限 {options.MaxToolCallsPerTurn}");
                yield break;
            }

            messages.Add(new ChatMessageDto(
                ChatRole.Assistant,
                assistantText.ToString(),
                ToolCalls: toolCalls));

            foreach (var toolCall in toolCalls)
            {
                cancellationToken.ThrowIfCancellationRequested();
                totalToolCalls++;

                if (totalToolCalls > options.MaxTotalToolCalls)
                {
                    yield return new AgentEvent.Failed(
                        ErrorCodes.AiIterationLimit,
                        $"工具调用总数超过上限 {options.MaxTotalToolCalls}");
                    yield break;
                }

                yield return new AgentEvent.ToolCallStarted(
                    toolCall.Id,
                    toolCall.Name,
                    toolCall.ArgumentsJson);

                var cacheKey = $"{toolCall.Name}:{toolCall.ArgumentsJson}";
                var started = Stopwatch.GetTimestamp();
                ToolCallResult? result = null;

                var definition = _toolRegistry.Find(toolCall.Name)?.Definition;
                var guard = definition is null
                    ? new PlanGuardDecision(true)
                    : planGuard.Inspect(definition, toolCall.ArgumentsJson);

                if (!guard.Allowed)
                {
                    result = ToolCallResult.Failure(
                        ErrorCodes.PlanRequired,
                        guard.Reason ?? "多设备写入必须使用 ControlDevices 执行计划");
                }
                else if (toolCallCache.TryGetValue(cacheKey, out var cached))
                {
                    result = cached;
                }
                else
                {
                    JsonElement arguments;

                    try
                    {
                        using var document = JsonDocument.Parse(
                            string.IsNullOrWhiteSpace(toolCall.ArgumentsJson)
                                ? "{}"
                                : toolCall.ArgumentsJson);
                        arguments = document.RootElement.Clone();
                    }
                    catch (JsonException)
                    {
                        result = ToolCallResult.Failure(
                            ErrorCodes.ToolInvalidArguments,
                            $"工具 {toolCall.Name} 的参数不是合法 JSON");
                        arguments = default;
                    }

                    result ??= await _toolRegistry.InvokeAsync(
                        toolCall.Name,
                        arguments,
                        request.ToolContext,
                        cancellationToken);

                    toolCallCache[cacheKey] = result;
                }

                var completedResult = result!;
                var durationMs = (int)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                var record = new ToolCallRecord(
                    toolCall.Id,
                    toolCall.Name,
                    toolCall.ArgumentsJson,
                    completedResult,
                    durationMs);

                records.Add(record);
                messages.Add(new ChatMessageDto(
                    ChatRole.Tool,
                    JsonSerializer.Serialize(completedResult, ToolJson.Options),
                    ToolCallId: toolCall.Id));

                yield return new AgentEvent.ToolCallCompleted(record);

                if (completedResult.Error?.Code == ErrorCodes.SafetyConfirmationRequired)
                {
                    var confirmation = _confirmations.Create(
                        request.ToolContext,
                        toolCall.Name,
                        toolCall.ArgumentsJson,
                        completedResult.Error.Message);

                    yield return new AgentEvent.ConfirmationRequired(
                        confirmation.Token,
                        confirmation.Summary,
                        confirmation.ExpiresAt,
                        toolCall.Name,
                        toolCall.ArgumentsJson);

                    yield break;
                }
            }
        }

        if (!completed)
        {
            yield return new AgentEvent.Failed(
                ErrorCodes.AiIterationLimit,
                $"已达到最大轮次 {options.MaxIterations}，任务未完成",
                Retryable: true);
        }
    }

    private static ChatUsage? AddUsage(ChatUsage? total, ChatUsage? turn)
    {
        if (turn is null)
        {
            return total;
        }

        return total is null
            ? turn
            : new ChatUsage(
                total.PromptTokens + turn.PromptTokens,
                total.CompletionTokens + turn.CompletionTokens);
    }

    private static AgentEvent.Failed ToFailure(Exception exception)
    {
        return exception is AppException appException
            ? new AgentEvent.Failed(appException.Code, appException.Message)
            : new AgentEvent.Failed(
                ErrorCodes.AiProviderUnavailable,
                "创建模型 Provider 失败");
    }
}
