using System.Text.Json.Nodes;
using HomeAI.Ai.Models;

namespace HomeAI.Ai.Agent;

public sealed record ToolCallRecord(
    string ToolCallId,
    string ToolName,
    string ArgumentsJson,
    ToolCallResult Result,
    int DurationMs);

public sealed record AgentTurnResult(
    string FinalText,
    IReadOnlyList<ToolCallRecord> ToolCalls,
    int Iterations,
    ChatUsage? Usage);

public abstract record AgentEvent
{
    public sealed record ContentDelta(string Text) : AgentEvent;

    public sealed record ReasoningDelta(string Text) : AgentEvent;

    public sealed record ToolCallStarted(
        string ToolCallId,
        string ToolName,
        string ArgumentsJson) : AgentEvent;

    public sealed record ToolCallCompleted(ToolCallRecord Record) : AgentEvent;

    public sealed record ConfirmationRequired(
        Guid Token,
        string Summary,
        DateTimeOffset ExpiresAt,
        string ToolName,
        string ArgumentsJson) : AgentEvent;

    public sealed record Completed(AgentTurnResult Result) : AgentEvent;

    public sealed record Failed(string Code, string Message, bool Retryable = false) : AgentEvent;
}

public sealed record AgentRunOptions(
    int MaxIterations = 6,
    int MaxToolCallsPerTurn = 8,
    int MaxTotalToolCalls = 16);

public sealed record AgentTurnRequest(
    ChatRequest ChatRequest,
    ToolContext ToolContext,
    Guid? ModelConfigId = null,
    AgentRunOptions? Options = null)
{
    public AgentRunOptions EffectiveOptions => Options ?? new AgentRunOptions();
}
