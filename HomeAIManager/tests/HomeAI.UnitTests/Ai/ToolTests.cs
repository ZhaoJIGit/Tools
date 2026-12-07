using System.Text.Json;
using System.Text.Json.Nodes;
using HomeAI.Ai.Abstractions;
using HomeAI.Ai.Models;
using HomeAI.Ai.Tools;
using HomeAI.Ai.Tools.BuiltIn;
using HomeAI.Devices.Abstractions;
using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;
using HomeAI.HomeState.Abstractions;
using HomeAI.Shared.Results;
using HomeAI.TestSupport.Tools;
using Microsoft.Extensions.Logging.Abstractions;

namespace HomeAI.UnitTests.Ai;

public sealed class ToolTests
{
    [Fact]
    public void All_built_in_tools_have_unique_names_and_valid_schemas()
    {
        var registry = BuildRegistry(new FakeDeviceQueryService(), new FakeDeviceControlHub());

        Assert.Equal(10, registry.Definitions.Count);
        Assert.Equal(
            registry.Definitions.Count,
            registry.Definitions.Select(definition => definition.Name).Distinct(StringComparer.Ordinal).Count());
        Assert.All(registry.Definitions, definition =>
        {
            Assert.False(string.IsNullOrWhiteSpace(definition.Description));
            Assert.Equal("object", definition.Parameters["type"]!.GetValue<string>());
            Assert.True(definition.Timeout is null || definition.Timeout > TimeSpan.Zero);
        });
    }

    [Fact]
    public async Task Unknown_tool_returns_not_found()
    {
        var ct = TestContext.Current.CancellationToken;
        var registry = BuildRegistry(new FakeDeviceQueryService(), new FakeDeviceControlHub());

        var result = await registry.InvokeAsync("MissingTool", Args("{}"), Context(), ct);

        Assert.False(result.Ok);
        Assert.Equal(ErrorCodes.ToolNotFound, result.Error!.Code);
    }

    [Fact]
    public async Task Missing_required_argument_is_invalid_arguments()
    {
        var ct = TestContext.Current.CancellationToken;
        var registry = BuildRegistry(new FakeDeviceQueryService(), new FakeDeviceControlHub());

        var result = await registry.InvokeAsync("ControlDevice", Args("""{"capability":"Power","action":"on"}"""), Context(), ct);

        Assert.False(result.Ok);
        Assert.Equal(ErrorCodes.ToolInvalidArguments, result.Error!.Code);
        Assert.Contains("deviceRef", result.Error.FieldErrors!.Keys);
    }

    [Fact]
    public async Task GetDeviceList_passes_filters_and_returns_count()
    {
        var ct = TestContext.Current.CancellationToken;
        var query = new FakeDeviceQueryService();
        query.Devices.Add(Device("客厅灯", DeviceType.Light));
        var registry = BuildRegistry(query, new FakeDeviceControlHub());

        var result = await registry.InvokeAsync(
            "GetDeviceList",
            Args("""{"deviceType":"Light","onlineOnly":true,"limit":5}"""),
            Context(),
            ct);

        Assert.True(result.Ok);
        Assert.Equal(1, result.Data!["count"]!.GetValue<int>());
        Assert.Equal(DeviceType.Light, query.LastDeviceType);
        Assert.True(query.LastOnlineOnly);
        Assert.Equal(5, query.LastLimit);
    }

    [Fact]
    public async Task ControlDevice_resolves_name_and_calls_hub()
    {
        var ct = TestContext.Current.CancellationToken;
        var query = new FakeDeviceQueryService();
        var device = Device("客厅灯", DeviceType.Light);
        query.Devices.Add(device);
        var hub = new FakeDeviceControlHub();
        var registry = BuildRegistry(query, hub);

        var result = await registry.InvokeAsync(
            "ControlDevice",
            Args("""{"deviceRef":"客厅灯","capability":"Power","action":"on"}"""),
            Context(),
            ct);

        Assert.True(result.Ok);
        var command = Assert.Single(hub.Commands);
        Assert.Equal(device.Id, command.DeviceId);
        Assert.Equal(Capability.Power, command.Capability);
        Assert.Equal("on", command.Action);
    }

    [Fact]
    public async Task ControlDevice_reports_hub_rejection()
    {
        var ct = TestContext.Current.CancellationToken;
        var query = new FakeDeviceQueryService();
        var device = Device("客厅灯", DeviceType.Light);
        query.Devices.Add(device);
        var hub = new FakeDeviceControlHub
        {
            ExecuteHandler = command => new CommandResult(
                CommandStatus.Rejected,
                command.DeviceId,
                command.Capability,
                command.Action,
                ErrorCodes.SafetyDenied,
                "AI 不得操作")
        };
        var registry = BuildRegistry(query, hub);

        var result = await registry.InvokeAsync(
            "ControlDevice",
            Args("""{"deviceRef":"客厅灯","capability":"Power","action":"on"}"""),
            Context(),
            ct);

        Assert.False(result.Ok);
        Assert.Equal(ErrorCodes.SafetyDenied, result.Error!.Code);
        Assert.NotNull(result.Data);
    }

    [Fact]
    public async Task ControlDevices_builds_plan_with_two_steps()
    {
        var ct = TestContext.Current.CancellationToken;
        var query = new FakeDeviceQueryService();
        query.Devices.Add(Device("客厅灯", DeviceType.Light));
        query.Devices.Add(Device("餐厅灯", DeviceType.Light));
        var hub = new FakeDeviceControlHub();
        var registry = BuildRegistry(query, hub);

        var result = await registry.InvokeAsync(
            "ControlDevices",
            Args("""
                {"actions":[
                  {"deviceRef":"客厅灯","capability":"Power","action":"on"},
                  {"deviceRef":"餐厅灯","capability":"Power","action":"on"}
                ]}
                """),
            Context(),
            ct);

        Assert.True(result.Ok);
        var plan = Assert.Single(hub.Plans);
        Assert.Equal(2, plan.Steps.Count);
        Assert.Equal(0, plan.Steps[0].Order);
        Assert.Equal(1, plan.Steps[1].Order);
    }

    [Fact]
    public async Task ControlDevices_rejects_more_than_ten_actions()
    {
        var ct = TestContext.Current.CancellationToken;
        var registry = BuildRegistry(new FakeDeviceQueryService(), new FakeDeviceControlHub());
        var actions = new JsonArray();

        for (var index = 0; index < 11; index++)
        {
            actions.Add(new JsonObject
            {
                ["deviceRef"] = Guid.NewGuid().ToString(),
                ["capability"] = "Power",
                ["action"] = "on"
            });
        }

        var result = await registry.InvokeAsync(
            "ControlDevices",
            Args(new JsonObject { ["actions"] = actions }.ToJsonString()),
            Context(),
            ct);

        Assert.False(result.Ok);
        Assert.Equal(ErrorCodes.ToolInvalidArguments, result.Error!.Code);
    }

    [Fact]
    public async Task ExecuteScene_reports_failure_status()
    {
        var ct = TestContext.Current.CancellationToken;
        var scenes = new FakeSceneService();
        var scene = new HomeAI.Automation.Scenes.SceneSummary(
            Guid.NewGuid(), "观影模式", "描述", true, true);
        scenes.Scenes.Add(scene);
        scenes.ExecutionResult = new HomeAI.Automation.Scenes.SceneExecutionResult(
            scene.Id, "PartiallyFailed", [], ErrorCodes.SceneExecutionFailed, "部分设备离线");

        var registry = BuildRegistry(
            new FakeDeviceQueryService(),
            new FakeDeviceControlHub(),
            scenes: scenes);

        var result = await registry.InvokeAsync(
            "ExecuteScene",
            Args("""{"sceneRef":"观影模式"}"""),
            Context(),
            ct);

        Assert.False(result.Ok);
        Assert.Equal(ErrorCodes.SceneExecutionFailed, result.Error!.Code);
    }

    [Fact]
    public async Task GetHomeStatus_returns_snapshot()
    {
        var ct = TestContext.Current.CancellationToken;
        var homeStatus = new FakeHomeStatusProvider
        {
            Snapshot = new HomeSnapshot(
                Guid.Empty,
                OccupancyState.Occupied,
                false,
                HomeLockState.Locked,
                HomeGasState.Normal,
                2,
                4,
                5,
                6,
                [new RoomSnapshot(Guid.NewGuid(), "客厅", OccupancyState.Occupied, 2, 4, 5, 6, 23.5, 45, 120)],
                DateTimeOffset.UtcNow,
                false)
        };

        var registry = BuildRegistry(
            new FakeDeviceQueryService(),
            new FakeDeviceControlHub(),
            homeStatus: homeStatus);

        var result = await registry.InvokeAsync("GetHomeStatus", Args("{}"), Context(), ct);

        Assert.True(result.Ok);
        Assert.Equal(2, result.Data!["lightsOn"]!.GetValue<int>());
        Assert.Equal(5, result.Data["devicesOnline"]!.GetValue<int>());
    }

    private static ToolRegistry BuildRegistry(
        FakeDeviceQueryService query,
        FakeDeviceControlHub hub,
        FakeHomeStatusProvider? homeStatus = null,
        FakeSceneService? scenes = null)
    {
        return new ToolRegistry(
            [
                new GetHomeStatusTool(homeStatus ?? new FakeHomeStatusProvider()),
                new GetDeviceListTool(query),
                new GetDeviceStatusTool(query),
                new ControlDeviceTool(query, hub),
                new ControlDevicesTool(query, hub),
                new ExecuteSceneTool(scenes ?? new FakeSceneService()),
                new GetSceneListTool(scenes ?? new FakeSceneService()),
                new GetAutomationListTool(new FakeAutomationQueryService()),
                new GetEnvironmentTool(new FakeEnvironmentService()),
                new GetUserPreferencesTool(new FakeUserPreferenceService())
            ],
            NullLogger<ToolRegistry>.Instance);
    }

    private static ToolContext Context()
        => new(Guid.NewGuid(), Actor: ActorType.User);

    private static DeviceSummary Device(string name, DeviceType type)
        => new(
            Guid.NewGuid(),
            name,
            type,
            RoomId: null,
            Online: true,
            [Capability.Power, Capability.Brightness],
            new Dictionary<Capability, object?> { [Capability.Power] = "off" });

    private static JsonElement Args(string json)
        => JsonDocument.Parse(json).RootElement.Clone();
}
