using System.Text.Json;
using System.Text.Json.Nodes;
using HomeAI.Ai.Abstractions;
using HomeAI.Ai.Models;
using HomeAI.HomeState.Abstractions;

namespace HomeAI.Ai.Tools.BuiltIn;

public sealed class GetHomeStatusTool : IAgentTool
{
    private readonly IHomeStatusProvider _homeStatus;

    public GetHomeStatusTool(IHomeStatusProvider homeStatus)
    {
        _homeStatus = homeStatus;
    }

    public ToolDefinition Definition { get; } = new(
        "GetHomeStatus",
        "查询家庭整体状态：是否有人、是否夜间、灯的数量、在线设备与房间快照。",
        ToolSchema.EmptyObject(),
        ReadOnly: true);

    public async Task<ToolCallResult> ExecuteAsync(
        ToolContext context,
        JsonElement arguments,
        CancellationToken cancellationToken = default)
    {
        var snapshot = await _homeStatus.GetAsync(context.HomeId, cancellationToken);
        return ToolCallResult.Success(ToolJson.ToNode(snapshot));
    }
}

public sealed class GetEnvironmentTool : IAgentTool
{
    private readonly IEnvironmentService _environment;

    public GetEnvironmentTool(IEnvironmentService environment)
    {
        _environment = environment;
    }

    public ToolDefinition Definition { get; } = new(
        "GetEnvironment",
        "查询室内外温湿度与光照；可指定房间 ID。",
        ToolSchema.Object(
            new Dictionary<string, JsonObject>
            {
                ["roomId"] = ToolSchema.String("房间 ID（GUID），可选")
            }),
        ReadOnly: true);

    public async Task<ToolCallResult> ExecuteAsync(
        ToolContext context,
        JsonElement arguments,
        CancellationToken cancellationToken = default)
    {
        var roomId = ToolArgumentReader.OptionalGuid(arguments, "roomId");
        var snapshot = await _environment.GetAsync(context.HomeId, roomId, cancellationToken);
        return ToolCallResult.Success(ToolJson.ToNode(snapshot));
    }
}

public sealed class GetUserPreferencesTool : IAgentTool
{
    private readonly IUserPreferenceService _preferences;

    public GetUserPreferencesTool(IUserPreferenceService preferences)
    {
        _preferences = preferences;
    }

    public ToolDefinition Definition { get; } = new(
        "GetUserPreferences",
        "读取家庭成员的显式偏好（温度、亮度、作息等）。学习型偏好不参与决策；无偏好时返回空列表，不编造。",
        ToolSchema.Object(
            new Dictionary<string, JsonObject>
            {
                ["memberId"] = ToolSchema.String("成员 ID（GUID），可选"),
                ["keys"] = ToolSchema.Array(
                    "偏好键列表，可选",
                    ToolSchema.String("偏好键"),
                    maxItems: 20)
            }),
        ReadOnly: true);

    public async Task<ToolCallResult> ExecuteAsync(
        ToolContext context,
        JsonElement arguments,
        CancellationToken cancellationToken = default)
    {
        var memberId = ToolArgumentReader.OptionalGuid(arguments, "memberId");
        var keys = ToolArgumentReader.OptionalStringArray(arguments, "keys");
        var preferences = await _preferences.GetExplicitAsync(context.HomeId, memberId, keys, cancellationToken);

        return ToolCallResult.Success(
            new JsonObject
            {
                ["count"] = preferences.Count,
                ["preferences"] = ToolJson.ToNode(preferences)
            },
            new ToolMeta(Count: preferences.Count));
    }
}
