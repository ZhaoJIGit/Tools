using System.Text.Json;
using HomeAI.Ai.Models;

namespace HomeAI.Ai.Abstractions;

public interface IAgentTool
{
    ToolDefinition Definition { get; }

    Task<ToolCallResult> ExecuteAsync(
        ToolContext context,
        JsonElement arguments,
        CancellationToken cancellationToken = default);
}

public interface IToolRegistry
{
    IReadOnlyList<ToolDefinition> Definitions { get; }

    IAgentTool? Find(string toolName);

    Task<ToolCallResult> InvokeAsync(
        string toolName,
        JsonElement arguments,
        ToolContext context,
        CancellationToken cancellationToken = default);
}
