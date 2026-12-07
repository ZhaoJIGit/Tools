using System.Text.Json;
using HomeAI.Ai.Abstractions;
using HomeAI.Ai.Models;
using HomeAI.Shared.Exceptions;
using HomeAI.Shared.Results;
using Microsoft.Extensions.Logging;

namespace HomeAI.Ai.Tools;

public sealed class ToolRegistry : IToolRegistry
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    private readonly Dictionary<string, IAgentTool> _tools;
    private readonly ILogger<ToolRegistry> _logger;

    public ToolRegistry(IEnumerable<IAgentTool> tools, ILogger<ToolRegistry> logger)
    {
        _tools = new Dictionary<string, IAgentTool>(StringComparer.OrdinalIgnoreCase);
        _logger = logger;

        foreach (var tool in tools)
        {
            if (!_tools.TryAdd(tool.Definition.Name, tool))
            {
                throw new InvalidOperationException($"重复注册工具：{tool.Definition.Name}");
            }
        }
    }

    public IReadOnlyList<ToolDefinition> Definitions
        => _tools.Values.Select(tool => tool.Definition).ToList();

    public IAgentTool? Find(string toolName)
        => _tools.GetValueOrDefault(toolName);

    public async Task<ToolCallResult> InvokeAsync(
        string toolName,
        JsonElement arguments,
        ToolContext context,
        CancellationToken cancellationToken = default)
    {
        if (!_tools.TryGetValue(toolName, out var tool))
        {
            return ToolCallResult.Failure(
                ErrorCodes.ToolNotFound,
                $"未知工具：{toolName}");
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(tool.Definition.Timeout ?? DefaultTimeout);

        try
        {
            return await tool.ExecuteAsync(context, arguments, timeoutCts.Token);
        }
        catch (ToolArgumentException exception)
        {
            return ToolCallResult.Failure(
                ErrorCodes.ToolInvalidArguments,
                exception.Message,
                exception.FieldErrors);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ToolCallResult.Failure(
                ErrorCodes.ToolTimeout,
                $"工具 {toolName} 执行超时",
                retryable: true);
        }
        catch (OperationCanceledException)
        {
            return ToolCallResult.Failure(ErrorCodes.AiCancelled, "工具调用已取消");
        }
        catch (AppException exception)
        {
            return ToolCallResult.Failure(exception.Code, exception.Message);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "工具 {ToolName} 执行异常", toolName);
            return ToolCallResult.Failure(
                ErrorCodes.ToolExecutionFailed,
                $"工具 {toolName} 执行失败");
        }
    }
}
