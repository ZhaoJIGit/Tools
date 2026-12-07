using System.Text.Json;
using HomeAI.Automation.Scenes;
using HomeAI.Devices.Abstractions;
using HomeAI.Devices.Models;
using HomeAI.Domain.Entities;
using HomeAI.Domain.Enums;
using HomeAI.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HomeAI.Infrastructure.Persistence.HomeAutomation;

public sealed class SceneService : ISceneService
{
    private readonly HomeAIDbContext _db;
    private readonly IDeviceControlHub _hub;
    private readonly SceneEventHub _sceneEvents;

    public SceneService(HomeAIDbContext db, IDeviceControlHub hub, SceneEventHub sceneEvents)
    {
        _db = db;
        _hub = hub;
        _sceneEvents = sceneEvents;
    }

    public async Task<SceneSummary> CreateAsync(
        Guid homeId,
        SceneInput input,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(input.Name))
        {
            throw new ArgumentException("场景名称不能为空", nameof(input));
        }

        var scene = new Scene
        {
            HomeId = homeId,
            Name = input.Name.Trim(),
            Description = input.Description,
            Icon = input.Icon,
            Enabled = input.Enabled,
            SortOrder = 100
        };

        ApplyActions(scene, input.Actions);
        _db.Scenes.Add(scene);
        await _db.SaveChangesAsync(cancellationToken);

        return new SceneSummary(scene.Id, scene.Name, scene.Description, scene.Enabled, scene.IsBuiltIn);
    }

    public async Task<SceneSummary?> UpdateAsync(
        Guid homeId,
        Guid sceneId,
        SceneInput input,
        CancellationToken cancellationToken = default)
    {
        var scene = await _db.Scenes
            .Include(item => item.Actions)
            .FirstOrDefaultAsync(item => item.HomeId == homeId && item.Id == sceneId, cancellationToken);

        if (scene is null)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(input.Name))
        {
            throw new ArgumentException("场景名称不能为空", nameof(input));
        }

        scene.Name = input.Name.Trim();
        scene.Description = input.Description;
        scene.Icon = input.Icon;
        scene.Enabled = input.Enabled;
        _db.SceneActions.RemoveRange(scene.Actions);
        scene.Actions.Clear();
        ApplyActions(scene, input.Actions);
        await _db.SaveChangesAsync(cancellationToken);

        return new SceneSummary(scene.Id, scene.Name, scene.Description, scene.Enabled, scene.IsBuiltIn);
    }

    public async Task<bool> DeleteAsync(
        Guid homeId,
        Guid sceneId,
        CancellationToken cancellationToken = default)
    {
        var scene = await _db.Scenes
            .FirstOrDefaultAsync(item => item.HomeId == homeId && item.Id == sceneId, cancellationToken);

        if (scene is null || scene.IsBuiltIn)
        {
            return false;
        }

        scene.IsDeleted = true;
        scene.DeletedAt = DateTimeOffset.UtcNow;
        scene.Enabled = false;
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static void ApplyActions(Scene scene, IReadOnlyList<SceneActionInput> actions)
    {
        var order = 0;

        foreach (var action in actions)
        {
            var capability = action.Capability;
            scene.Actions.Add(new SceneAction
            {
                DeviceId = action.DeviceId,
                StepOrder = action.StepOrder > 0 ? action.StepOrder : order,
                DelayMs = Math.Max(0, action.DelayMs),
                ContinueOnError = action.ContinueOnError,
                CommandJson = JsonSerializer.Serialize(new Dictionary<string, object?>
                {
                    ["capability"] = capability,
                    ["action"] = action.Action,
                    ["parameters"] = action.Parameters
                })
            });

            order++;
        }
    }

    public async Task<IReadOnlyList<SceneSummary>> ListAsync(
        Guid homeId,
        CancellationToken cancellationToken = default)
    {
        await EnsureBuiltInActionsAsync(homeId, cancellationToken);

        return await _db.Scenes
            .AsNoTracking()
            .Where(scene => scene.HomeId == homeId)
            .OrderBy(scene => scene.SortOrder)
            .Select(scene => new SceneSummary(
                scene.Id,
                scene.Name,
                scene.Description,
                scene.Enabled,
                scene.IsBuiltIn))
            .ToListAsync(cancellationToken);
    }

    public async Task<SceneSummary?> FindAsync(
        Guid homeId,
        string sceneReference,
        CancellationToken cancellationToken = default)
    {
        await EnsureBuiltInActionsAsync(homeId, cancellationToken);

        var query = _db.Scenes.AsNoTracking().Where(scene => scene.HomeId == homeId);

        if (Guid.TryParse(sceneReference, out var id))
        {
            return await query
                .Where(scene => scene.Id == id)
                .Select(scene => new SceneSummary(scene.Id, scene.Name, scene.Description, scene.Enabled, scene.IsBuiltIn))
                .FirstOrDefaultAsync(cancellationToken);
        }

        var scenes = await query
            .Where(scene => scene.Name == sceneReference)
            .Select(scene => new SceneSummary(scene.Id, scene.Name, scene.Description, scene.Enabled, scene.IsBuiltIn))
            .ToListAsync(cancellationToken);

        return scenes.Count == 1 ? scenes[0] : null;
    }

    public async Task<SceneDetail?> GetAsync(
        Guid homeId,
        Guid sceneId,
        CancellationToken cancellationToken = default)
    {
        await EnsureBuiltInActionsAsync(homeId, cancellationToken);

        var scene = await _db.Scenes
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.HomeId == homeId && item.Id == sceneId, cancellationToken);

        if (scene is null)
        {
            return null;
        }

        var actions = await _db.SceneActions
            .AsNoTracking()
            .Where(action => action.SceneId == scene.Id)
            .OrderBy(action => action.StepOrder)
            .ToListAsync(cancellationToken);

        var details = actions.Select((action, index) =>
        {
            TryParseAction(action.CommandJson, out var capability, out var verb, out var parameters, out _);

            return new SceneActionDetail(
                index,
                action.DeviceId,
                capability.ToString(),
                verb,
                parameters,
                action.StepOrder,
                action.DelayMs,
                action.ContinueOnError);
        }).ToList();

        return new SceneDetail(
            scene.Id,
            scene.Name,
            scene.Description,
            scene.Icon,
            scene.Enabled,
            scene.IsBuiltIn,
            details);
    }

    public async Task<SceneExecutionResult> ExecuteAsync(
        Guid homeId,
        string sceneReference,
        CommandContext context,
        CancellationToken cancellationToken = default)
    {
        var scene = await FindAsync(homeId, sceneReference, cancellationToken);

        if (scene is null)
        {
            return new SceneExecutionResult(Guid.Empty, "Failed", [], "scene.not_found", "场景不存在");
        }

        if (!scene.Enabled)
        {
            return new SceneExecutionResult(scene.Id, "Failed", [], "scene.disabled", "场景已禁用");
        }

        var actions = await _db.SceneActions
            .AsNoTracking()
            .Where(action => action.SceneId == scene.Id)
            .OrderBy(action => action.StepOrder)
            .ToListAsync(cancellationToken);

        var steps = new List<SceneStepResult>();
        var stopped = false;

        for (var index = 0; index < actions.Count; index++)
        {
            if (stopped)
            {
                steps.Add(new SceneStepResult(index, actions[index].DeviceId, "NotRun", null, "前序步骤失败"));
                continue;
            }

            var action = actions[index];

            if (action.DeviceId is null)
            {
                steps.Add(new SceneStepResult(index, null, "Failed", "device.not_found", "场景动作缺少设备"));
                if (!action.ContinueOnError) stopped = true;
                continue;
            }

            if (!TryParseAction(action.CommandJson, out var capability, out var verb, out var parameters, out var error))
            {
                steps.Add(new SceneStepResult(index, action.DeviceId, "Failed", "device.command_invalid", error));
                if (!action.ContinueOnError) stopped = true;
                continue;
            }

            if (action.DelayMs > 0)
            {
                await Task.Delay(action.DelayMs, cancellationToken);
            }

            var result = await _hub.ExecuteAsync(
                new DeviceCommand(action.DeviceId.Value, capability, verb, parameters),
                context,
                cancellationToken);

            steps.Add(new SceneStepResult(
                index,
                action.DeviceId,
                result.Status.ToString(),
                result.ErrorCode,
                result.ErrorMessage));

            if (!result.IsSuccess && !action.ContinueOnError)
            {
                stopped = true;
            }
        }

        var status = steps.All(step => step.Status == "Succeeded")
            ? "Succeeded"
            : steps.Any(step => step.Status == "Succeeded") ? "PartiallyFailed" : "Failed";

        var executionResult = new SceneExecutionResult(
            scene.Id,
            status,
            steps,
            status == "Succeeded" ? null : "scene.execution_failed",
            status == "Succeeded" ? null : "部分或全部步骤未成功");

        if (status == "Succeeded")
        {
            _sceneEvents.Publish(scene.Id);
        }

        return executionResult;
    }

    private async Task EnsureBuiltInActionsAsync(Guid homeId, CancellationToken cancellationToken)
    {
        var scenes = await _db.Scenes
            .Include(scene => scene.Actions)
            .Where(scene => scene.HomeId == homeId && scene.IsBuiltIn && !scene.Actions.Any())
            .ToListAsync(cancellationToken);

        if (scenes.Count == 0)
        {
            return;
        }

        var devices = await _db.Devices
            .Where(device => device.HomeId == homeId && !device.IsDeleted)
            .ToListAsync(cancellationToken);

        foreach (var scene in scenes)
        {
            AddActions(scene, devices);
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    private static void AddActions(Scene scene, IReadOnlyList<Device> devices)
    {
        var specs = new List<(string DeviceName, Capability Capability, string Action, object? Value)>();

        switch (scene.Name)
        {
            case "回家模式":
                specs.Add(("客厅主灯", Capability.Power, "on", null));
                specs.Add(("客厅主灯", Capability.Brightness, "set", 80));
                specs.Add(("客厅空调", Capability.HvacMode, "set", "cool"));
                specs.Add(("客厅空调", Capability.TargetTemperature, "set", 26));
                specs.Add(("客厅窗帘", Capability.Position, "set", 50));
                break;

            case "离家模式":
                AddAll(devices, DeviceType.Light, specs, Capability.Power, "off");
                AddAll(devices, DeviceType.Climate, specs, Capability.Power, "off");
                AddAll(devices, DeviceType.Cover, specs, Capability.Position, 0);
                break;

            case "睡眠模式":
                AddAll(devices, DeviceType.Light, specs, Capability.Power, "off");
                AddAll(devices, DeviceType.Cover, specs, Capability.Position, 0);
                specs.Add(("主卧空调", Capability.TargetTemperature, "set", 25));
                break;

            case "起床模式":
                specs.Add(("主卧主灯", Capability.Power, "on", null));
                specs.Add(("主卧主灯", Capability.Brightness, "set", 60));
                specs.Add(("主卧窗帘", Capability.Position, "set", 80));
                specs.Add(("主卫镜前灯", Capability.Power, "on", null));
                break;

            case "观影模式":
                specs.Add(("客厅主灯", Capability.Power, "off", null));
                specs.Add(("客厅氛围灯带", Capability.Power, "on", null));
                specs.Add(("客厅氛围灯带", Capability.Brightness, "set", 15));
                specs.Add(("客厅窗帘", Capability.Position, "set", 0));
                specs.Add(("客厅电视", Capability.Power, "on", null));
                specs.Add(("客厅电视", Capability.Volume, "set", 20));
                break;

            case "阅读模式":
                specs.Add(("客厅主灯", Capability.Power, "on", null));
                specs.Add(("客厅主灯", Capability.Brightness, "set", 70));
                specs.Add(("客厅氛围灯带", Capability.Power, "off", null));
                break;

            case "全屋灯光":
                AddAll(devices, DeviceType.Light, specs, Capability.Power, "on");
                break;

            case "空调舒适":
                AddAll(devices, DeviceType.Climate, specs, Capability.HvacMode, "cool");
                AddAll(devices, DeviceType.Climate, specs, Capability.TargetTemperature, 26);
                break;
        }

        var step = 0;

        foreach (var spec in specs)
        {
            var device = devices.FirstOrDefault(item =>
                string.Equals(item.Name, spec.DeviceName, StringComparison.OrdinalIgnoreCase));

            if (device is null)
            {
                continue;
            }

            var parameters = spec.Value is null
                ? new Dictionary<string, object?>()
                : new Dictionary<string, object?> { ["value"] = spec.Value };

            scene.Actions.Add(new SceneAction
            {
                DeviceId = device.Id,
                StepOrder = step++,
                ContinueOnError = true,
                CommandJson = JsonSerializer.Serialize(new Dictionary<string, object?>
                {
                    ["capability"] = spec.Capability.ToString(),
                    ["action"] = spec.Action,
                    ["parameters"] = parameters
                })
            });
        }
    }

    private static void AddAll(
        IReadOnlyList<Device> devices,
        DeviceType deviceType,
        List<(string DeviceName, Capability Capability, string Action, object? Value)> specs,
        Capability capability,
        object? value)
    {
        // Power 能力只接受 on/off/toggle，不能使用 set；其余能力使用 set。
        var action = capability == Capability.Power && value is string power ? power : "set";

        foreach (var device in devices.Where(item => item.DeviceType == deviceType))
        {
            specs.Add((device.Name, capability, action, value));
        }
    }

    private static bool TryParseAction(
        string json,
        out Capability capability,
        out string action,
        out IReadOnlyDictionary<string, object?> parameters,
        out string? error)
    {
        capability = default;
        action = string.Empty;
        parameters = new Dictionary<string, object?>();
        error = null;

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            if (!root.TryGetProperty("capability", out var capabilityElement)
                || !Enum.TryParse(capabilityElement.GetString(), ignoreCase: true, out capability))
            {
                error = "场景动作 capability 不合法";
                return false;
            }

            if (!root.TryGetProperty("action", out var actionElement)
                || string.IsNullOrWhiteSpace(actionElement.GetString()))
            {
                error = "场景动作 action 缺失";
                return false;
            }

            action = actionElement.GetString()!;

            if (root.TryGetProperty("parameters", out var parametersElement)
                && parametersElement.ValueKind == JsonValueKind.Object)
            {
                parameters = parametersElement.EnumerateObject()
                    .ToDictionary(
                        property => property.Name,
                        property => (object?)property.Value.Clone(),
                        StringComparer.OrdinalIgnoreCase);
            }

            return true;
        }
        catch (JsonException)
        {
            error = "场景动作 JSON 不合法";
            return false;
        }
    }
}
