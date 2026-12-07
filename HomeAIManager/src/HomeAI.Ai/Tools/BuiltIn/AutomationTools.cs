using System.Text.Json;
using System.Text.Json.Nodes;
using HomeAI.Ai.Abstractions;
using HomeAI.Ai.Models;
using HomeAI.Automation.Rules;
using HomeAI.Automation.Scenes;
using HomeAI.Shared.Results;

namespace HomeAI.Ai.Tools.BuiltIn;

public sealed class GetSceneListTool : IAgentTool
{
    private readonly ISceneService _scenes;

    public GetSceneListTool(ISceneService scenes)
    {
        _scenes = scenes;
    }

    public ToolDefinition Definition { get; } = new(
        "GetSceneList",
        "查询可用场景（回家、离家、观影等）。",
        ToolSchema.EmptyObject(),
        ReadOnly: true);

    public async Task<ToolCallResult> ExecuteAsync(
        ToolContext context,
        JsonElement arguments,
        CancellationToken cancellationToken = default)
    {
        var scenes = await _scenes.ListAsync(context.HomeId, cancellationToken);

        return ToolCallResult.Success(
            new JsonObject
            {
                ["count"] = scenes.Count,
                ["scenes"] = ToolJson.ToNode(scenes)
            },
            new ToolMeta(Count: scenes.Count));
    }
}

public sealed class ExecuteSceneTool : IAgentTool
{
    private readonly ISceneService _scenes;

    public ExecuteSceneTool(ISceneService scenes)
    {
        _scenes = scenes;
    }

    public ToolDefinition Definition { get; } = new(
        "ExecuteScene",
        "执行指定场景。结果包含逐步骤状态；部分失败会如实返回。",
        ToolSchema.Object(
            new Dictionary<string, JsonObject>
            {
                ["sceneRef"] = ToolSchema.String("场景 ID（GUID）或场景名称")
            },
            "sceneRef"),
        ReadOnly: false);

    public async Task<ToolCallResult> ExecuteAsync(
        ToolContext context,
        JsonElement arguments,
        CancellationToken cancellationToken = default)
    {
        var reference = ToolArgumentReader.RequireString(arguments, "sceneRef");
        var scene = await _scenes.FindAsync(context.HomeId, reference, cancellationToken);

        if (scene is null)
        {
            return ToolCallResult.Failure(
                ErrorCodes.SceneNotFound,
                $"未找到场景或名称不唯一：{reference}");
        }

        var result = await _scenes.ExecuteAsync(
            context.HomeId,
            reference,
            ControlDeviceTool.ToCommandContext(context),
            cancellationToken);

        var data = ToolJson.ToNode(result);

        return string.Equals(result.Status, "Succeeded", StringComparison.OrdinalIgnoreCase)
            ? ToolCallResult.Success(data)
            : new ToolCallResult(
                false,
                data,
                new ToolError(
                    result.ErrorCode ?? ErrorCodes.SceneExecutionFailed,
                    result.Message ?? $"场景执行状态：{result.Status}"));
    }
}

public sealed class GetAutomationListTool : IAgentTool
{
    private readonly IAutomationQueryService _automations;

    public GetAutomationListTool(IAutomationQueryService automations)
    {
        _automations = automations;
    }

    public ToolDefinition Definition { get; } = new(
        "GetAutomationList",
        "查询自动化规则及启用状态。只读，不修改规则。",
        ToolSchema.Object(
            new Dictionary<string, JsonObject>
            {
                ["enabledOnly"] = ToolSchema.Boolean("是否只返回启用的规则", true)
            }),
        ReadOnly: true);

    public async Task<ToolCallResult> ExecuteAsync(
        ToolContext context,
        JsonElement arguments,
        CancellationToken cancellationToken = default)
    {
        var automations = await _automations.ListAsync(
            context.HomeId,
            ToolArgumentReader.OptionalBool(arguments, "enabledOnly", true),
            cancellationToken);

        return ToolCallResult.Success(
            new JsonObject
            {
                ["count"] = automations.Count,
                ["automations"] = ToolJson.ToNode(automations)
            },
            new ToolMeta(Count: automations.Count));
    }
}
