using System.Text.Json;
using System.Text.Json.Nodes;
using HomeAI.Ai.Abstractions;
using HomeAI.Ai.Models;
using HomeAI.Devices.Abstractions;
using HomeAI.Devices.Capabilities;
using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;
using HomeAI.Shared.Results;

namespace HomeAI.Ai.Tools.BuiltIn;

public sealed class GetDeviceListTool : IAgentTool
{
    private readonly IDeviceQueryService _devices;

    public GetDeviceListTool(IDeviceQueryService devices)
    {
        _devices = devices;
    }

    public ToolDefinition Definition { get; } = new(
        "GetDeviceList",
        "按房间、设备类型或在线状态查询设备列表。返回设备 ID、名称、类型、房间、在线状态与能力。",
        ToolSchema.Object(
            new Dictionary<string, JsonObject>
            {
                ["roomId"] = ToolSchema.String("房间 ID（GUID），可选"),
                ["deviceType"] = ToolSchema.String("设备类型", Enum.GetNames<DeviceType>()),
                ["onlineOnly"] = ToolSchema.Boolean("是否只返回在线设备", false),
                ["limit"] = ToolSchema.Integer("最多返回数量", 1, 50, 20)
            }),
        ReadOnly: true);

    public async Task<ToolCallResult> ExecuteAsync(
        ToolContext context,
        JsonElement arguments,
        CancellationToken cancellationToken = default)
    {
        var roomId = ToolArgumentReader.OptionalGuid(arguments, "roomId");
        var typeText = ToolArgumentReader.OptionalString(arguments, "deviceType");
        DeviceType? deviceType = null;

        if (!string.IsNullOrWhiteSpace(typeText))
        {
            if (!Enum.TryParse<DeviceType>(typeText, ignoreCase: true, out var parsed))
            {
                throw new ToolArgumentException(
                    "deviceType",
                    $"不支持的设备类型：{typeText}，可选：{string.Join("/", Enum.GetNames<DeviceType>())}");
            }

            deviceType = parsed;
        }

        var devices = await _devices.ListAsync(
            context.HomeId,
            roomId,
            deviceType,
            ToolArgumentReader.OptionalBool(arguments, "onlineOnly"),
            ToolArgumentReader.OptionalInt(arguments, "limit", 20, 1, 50),
            cancellationToken);

        return ToolCallResult.Success(
            new JsonObject
            {
                ["count"] = devices.Count,
                ["devices"] = ToolJson.ToNode(devices)
            },
            new ToolMeta(Count: devices.Count));
    }
}

public sealed class GetDeviceStatusTool : IAgentTool
{
    private readonly IDeviceQueryService _devices;

    public GetDeviceStatusTool(IDeviceQueryService devices)
    {
        _devices = devices;
    }

    public ToolDefinition Definition { get; } = new(
        "GetDeviceStatus",
        "查询单个设备的详细信息与当前状态。支持设备 ID 或设备名称。",
        ToolSchema.Object(
            new Dictionary<string, JsonObject>
            {
                ["deviceRef"] = ToolSchema.String("设备 ID（GUID）或设备名称")
            },
            "deviceRef"),
        ReadOnly: true);

    public async Task<ToolCallResult> ExecuteAsync(
        ToolContext context,
        JsonElement arguments,
        CancellationToken cancellationToken = default)
    {
        var reference = ToolArgumentReader.RequireString(arguments, "deviceRef");
        var device = await _devices.FindAsync(context.HomeId, reference, cancellationToken);

        if (device is null)
        {
            return ToolCallResult.Failure(
                ErrorCodes.DeviceNotFound,
                $"未找到设备或名称不唯一：{reference}");
        }

        return ToolCallResult.Success(ToolJson.ToNode(device));
    }
}

public sealed class ControlDeviceTool : IAgentTool
{
    private readonly IDeviceQueryService _devices;
    private readonly IDeviceControlHub _hub;

    public ControlDeviceTool(IDeviceQueryService devices, IDeviceControlHub hub)
    {
        _devices = devices;
        _hub = hub;
    }

    public ToolDefinition Definition { get; } = new(
        "ControlDevice",
        "控制单个设备的单个能力。执行前会校验参数与安全策略；结果会明确返回是否已生效。",
        ToolSchema.Object(
            new Dictionary<string, JsonObject>
            {
                ["deviceRef"] = ToolSchema.String("设备 ID（GUID）或设备名称"),
                ["capability"] = ToolSchema.String("能力", WritableCapabilities()),
                ["action"] = ToolSchema.String("动作，如 on/off/set/unlock/lock/play/pause"),
                ["parameters"] = ToolSchema.Object(
                    new Dictionary<string, JsonObject>
                    {
                        ["value"] = ToolSchema.String(
                            "目标值；数值能力使用 number，颜色使用 {h,s}，其他使用字符串")
                    })
            },
            "deviceRef",
            "capability",
            "action"),
        ReadOnly: false,
        RequiresConfirmation: true);

    public async Task<ToolCallResult> ExecuteAsync(
        ToolContext context,
        JsonElement arguments,
        CancellationToken cancellationToken = default)
    {
        var reference = ToolArgumentReader.RequireString(arguments, "deviceRef");
        var capability = ToolArgumentReader.RequireEnum<Capability>(arguments, "capability");
        var action = ToolArgumentReader.RequireString(arguments, "action");
        var parameters = ToolArgumentReader.OptionalObject(arguments, "parameters");

        var device = await _devices.FindAsync(context.HomeId, reference, cancellationToken);
        if (device is null)
        {
            return ToolCallResult.Failure(
                ErrorCodes.DeviceNotFound,
                $"未找到设备或名称不唯一：{reference}");
        }

        var result = await _hub.ExecuteAsync(
            new DeviceCommand(device.Id, capability, action, parameters),
            ToCommandContext(context),
            cancellationToken);

        var data = ToolJson.ToNode(result);

        return result.IsSuccess
            ? ToolCallResult.Success(data)
            : new ToolCallResult(
                false,
                data,
                new ToolError(
                    result.ErrorCode ?? ErrorCodes.ToolExecutionFailed,
                    result.ErrorMessage ?? $"设备命令状态：{result.Status}"));
    }

    internal static CommandContext ToCommandContext(ToolContext context)
        => new(
            context.Actor,
            context.ActorId,
            CorrelationId: context.CorrelationId,
            UserConfirmed: context.UserConfirmed,
            IsNight: context.IsNight,
            IsAway: context.IsAway);

    internal static IReadOnlyList<string> WritableCapabilities()
        => CapabilityCatalog.Default.All
            .Where(definition => definition.Writable)
            .Select(definition => definition.Capability.ToString())
            .ToList();
}

public sealed class ControlDevicesTool : IAgentTool
{
    private readonly IDeviceQueryService _devices;
    private readonly IDeviceControlHub _hub;

    public ControlDevicesTool(IDeviceQueryService devices, IDeviceControlHub hub)
    {
        _devices = devices;
        _hub = hub;
    }

    public ToolDefinition Definition { get; } = new(
        "ControlDevices",
        "一次控制多个设备。必须先生成执行计划并通过校验；返回逐步骤结果，部分失败不会伪装成功。",
        ToolSchema.Object(
            new Dictionary<string, JsonObject>
            {
                ["actions"] = ToolSchema.Array(
                    "动作列表（1–10 项）",
                    ToolSchema.Object(
                        new Dictionary<string, JsonObject>
                        {
                            ["deviceRef"] = ToolSchema.String("设备 ID 或名称"),
                            ["capability"] = ToolSchema.String("能力", ControlDeviceTool.WritableCapabilities()),
                            ["action"] = ToolSchema.String("动作"),
                            ["parameters"] = ToolSchema.Object(
                                new Dictionary<string, JsonObject>
                                {
                                    ["value"] = ToolSchema.String("目标值")
                                }),
                            ["continueOnError"] = ToolSchema.Boolean("失败后是否继续", true)
                        },
                        "deviceRef",
                        "capability",
                        "action"),
                    maxItems: 10)
            },
            "actions"),
        ReadOnly: false,
        RequiresConfirmation: true);

    public async Task<ToolCallResult> ExecuteAsync(
        ToolContext context,
        JsonElement arguments,
        CancellationToken cancellationToken = default)
    {
        var actions = ToolArgumentReader.RequireArray(arguments, "actions", 1, 10);
        var steps = new List<PlanStep>();
        var index = 0;

        foreach (var action in actions.EnumerateArray())
        {
            var reference = ToolArgumentReader.RequireString(action, "deviceRef");
            var device = await _devices.FindAsync(context.HomeId, reference, cancellationToken);

            if (device is null)
            {
                return ToolCallResult.Failure(
                    ErrorCodes.DeviceNotFound,
                    $"第 {index + 1} 项设备未找到或名称不唯一：{reference}");
            }

            steps.Add(new PlanStep(
                index,
                device.Id,
                ToolArgumentReader.RequireEnum<Capability>(action, "capability"),
                ToolArgumentReader.RequireString(action, "action"),
                ToolArgumentReader.OptionalObject(action, "parameters"),
                ToolArgumentReader.OptionalBool(action, "continueOnError", true)));

            index++;
        }

        var result = await _hub.ExecutePlanAsync(
            new ExecutionPlan(steps),
            ControlDeviceTool.ToCommandContext(context),
            cancellationToken);

        var data = ToolJson.ToNode(result);

        if (result.Success)
        {
            return ToolCallResult.Success(data);
        }

        var error = result.ValidationErrors?.FirstOrDefault();

        return new ToolCallResult(
            false,
            data,
            new ToolError(
                error?.Code ?? ErrorCodes.PlanInvalid,
                error?.Message ?? "多设备执行未全部成功"));
    }
}
