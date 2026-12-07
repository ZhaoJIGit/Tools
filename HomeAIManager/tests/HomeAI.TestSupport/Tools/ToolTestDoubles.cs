using HomeAI.Automation.Rules;
using HomeAI.Automation.Scenes;
using HomeAI.Devices.Abstractions;
using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;
using HomeAI.HomeState.Abstractions;

namespace HomeAI.TestSupport.Tools;

public sealed class FakeDeviceQueryService : IDeviceQueryService
{
    public List<DeviceSummary> Devices { get; } = [];

    public Guid? LastRoomId { get; private set; }

    public DeviceType? LastDeviceType { get; private set; }

    public bool LastOnlineOnly { get; private set; }

    public int LastLimit { get; private set; }

    public Task<IReadOnlyList<DeviceSummary>> ListAsync(
        Guid homeId,
        Guid? roomId,
        DeviceType? deviceType,
        bool onlineOnly,
        int limit,
        CancellationToken cancellationToken = default)
    {
        LastRoomId = roomId;
        LastDeviceType = deviceType;
        LastOnlineOnly = onlineOnly;
        LastLimit = limit;

        IReadOnlyList<DeviceSummary> result = Devices
            .Where(device => roomId is null || device.RoomId == roomId)
            .Where(device => deviceType is null || device.DeviceType == deviceType)
            .Where(device => !onlineOnly || device.Online)
            .Take(limit)
            .ToList();

        return Task.FromResult(result);
    }

    public Task<DeviceSummary?> FindAsync(
        Guid homeId,
        string deviceReference,
        CancellationToken cancellationToken = default)
    {
        var device = Devices.FirstOrDefault(item =>
            string.Equals(item.Id.ToString(), deviceReference, StringComparison.OrdinalIgnoreCase)
            || string.Equals(item.Name, deviceReference, StringComparison.OrdinalIgnoreCase));

        return Task.FromResult(device);
    }
}

public sealed class FakeDeviceControlHub : IDeviceControlHub
{
    public List<DeviceCommand> Commands { get; } = [];

    public List<ExecutionPlan> Plans { get; } = [];

    public Func<DeviceCommand, CommandResult>? ExecuteHandler { get; set; }

    public Func<ExecutionPlan, PlanResult>? PlanHandler { get; set; }

    public Task<CommandResult> ExecuteAsync(
        DeviceCommand command,
        CommandContext context,
        CancellationToken cancellationToken = default)
    {
        Commands.Add(command);
        return Task.FromResult(ExecuteHandler?.Invoke(command)
            ?? new CommandResult(CommandStatus.Succeeded, command.DeviceId, command.Capability, command.Action));
    }

    public Task<PlanResult> ExecutePlanAsync(
        ExecutionPlan plan,
        CommandContext context,
        CancellationToken cancellationToken = default)
    {
        Plans.Add(plan);

        if (PlanHandler is not null)
        {
            return Task.FromResult(PlanHandler(plan));
        }

        var steps = plan.Steps
            .Select((step, index) => new PlanStepResult(
                index,
                step.DeviceId,
                new CommandResult(CommandStatus.Succeeded, step.DeviceId, step.Capability, step.Action)))
            .ToList();

        return Task.FromResult(new PlanResult(true, steps));
    }
}

public sealed class FakeHomeStatusProvider : IHomeStatusProvider
{
    public HomeSnapshot Snapshot { get; set; } = new(
        Guid.Empty,
        OccupancyState.Unknown,
        false,
        HomeLockState.Unknown,
        HomeGasState.Unknown,
        0,
        0,
        0,
        0,
        [],
        DateTimeOffset.MinValue,
        false);

    public Task<HomeSnapshot> GetAsync(Guid homeId, CancellationToken cancellationToken = default)
        => Task.FromResult(Snapshot with { HomeId = homeId });
}

public sealed class FakeEnvironmentService : IEnvironmentService
{
    public EnvironmentSnapshot Snapshot { get; set; } = new(null, null, null, null, []);

    public Task<EnvironmentSnapshot> GetAsync(
        Guid homeId,
        Guid? roomId,
        CancellationToken cancellationToken = default)
        => Task.FromResult(Snapshot);
}

public sealed class FakeUserPreferenceService : IUserPreferenceService
{
    public List<UserPreference> Preferences { get; } = [];

    public Task<IReadOnlyList<UserPreference>> GetAsync(
        Guid homeId,
        Guid? memberId,
        IReadOnlyList<string>? keys,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<UserPreference> result = keys is null
            ? Preferences
            : Preferences.Where(preference => keys.Contains(preference.Key)).ToList();

        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<UserPreference>> GetExplicitAsync(
        Guid homeId,
        Guid? memberId,
        IReadOnlyList<string>? keys,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<UserPreference> result = Preferences
            .Where(preference => string.Equals(preference.Source, "Explicit", StringComparison.OrdinalIgnoreCase))
            .Where(preference => keys is null || keys.Contains(preference.Key))
            .ToList();

        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<string>> GetPromptLinesAsync(
        Guid homeId,
        Guid? memberId,
        CancellationToken cancellationToken = default)
        => Task.FromResult(
            HomeAI.HomeState.Prompting.PromptTextFormatter.FormatPreferences(
                Preferences.Where(preference =>
                    string.Equals(preference.Source, "Explicit", StringComparison.OrdinalIgnoreCase))));
}

public sealed class FakeSceneService : ISceneService
{
    public List<SceneSummary> Scenes { get; } = [];

    public SceneExecutionResult ExecutionResult { get; set; } =
        new(Guid.Empty, "Succeeded", []);

    public Task<IReadOnlyList<SceneSummary>> ListAsync(
        Guid homeId,
        CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<SceneSummary>>(Scenes);

    public Task<SceneSummary?> FindAsync(
        Guid homeId,
        string sceneReference,
        CancellationToken cancellationToken = default)
    {
        var scene = Scenes.FirstOrDefault(item =>
            string.Equals(item.Id.ToString(), sceneReference, StringComparison.OrdinalIgnoreCase)
            || string.Equals(item.Name, sceneReference, StringComparison.OrdinalIgnoreCase));

        return Task.FromResult(scene);
    }

    public Task<SceneSummary> CreateAsync(
        Guid homeId,
        SceneInput input,
        CancellationToken cancellationToken = default)
    {
        var scene = new SceneSummary(Guid.NewGuid(), input.Name, input.Description, input.Enabled, false);
        Scenes.Add(scene);
        return Task.FromResult(scene);
    }

    public Task<SceneSummary?> UpdateAsync(
        Guid homeId,
        Guid sceneId,
        SceneInput input,
        CancellationToken cancellationToken = default)
    {
        var index = Scenes.FindIndex(item => item.Id == sceneId);
        if (index < 0)
        {
            return Task.FromResult<SceneSummary?>(null);
        }

        var updated = new SceneSummary(sceneId, input.Name, input.Description, input.Enabled, Scenes[index].IsBuiltIn);
        Scenes[index] = updated;
        return Task.FromResult<SceneSummary?>(updated);
    }

    public Task<bool> DeleteAsync(
        Guid homeId,
        Guid sceneId,
        CancellationToken cancellationToken = default)
    {
        var scene = Scenes.FirstOrDefault(item => item.Id == sceneId);
        return Task.FromResult(scene is not null && !scene.IsBuiltIn && Scenes.Remove(scene));
    }

    public Task<SceneExecutionResult> ExecuteAsync(
        Guid homeId,
        string sceneReference,
        CommandContext context,
        CancellationToken cancellationToken = default)
        => Task.FromResult(ExecutionResult);

    public Task<SceneDetail?> GetAsync(
        Guid homeId,
        Guid sceneId,
        CancellationToken cancellationToken = default)
    {
        var scene = Scenes.FirstOrDefault(item => item.Id == sceneId);

        return Task.FromResult(scene is null
            ? null
            : new SceneDetail(
                scene.Id,
                scene.Name,
                scene.Description,
                null,
                scene.Enabled,
                scene.IsBuiltIn,
                []));
    }
}

public sealed class FakeAutomationQueryService : IAutomationQueryService
{
    public List<AutomationSummary> Automations { get; } = [];

    public Task<IReadOnlyList<AutomationSummary>> ListAsync(
        Guid homeId,
        bool enabledOnly,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<AutomationSummary> result = enabledOnly
            ? Automations.Where(item => item.Enabled).ToList()
            : Automations;

        return Task.FromResult(result);
    }
}
