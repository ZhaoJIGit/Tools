using HomeAI.Devices.Abstractions;
using HomeAI.Devices.Capabilities;
using HomeAI.Devices.Control;
using HomeAI.Devices.Models;
using HomeAI.Devices.Safety;
using HomeAI.Domain.Enums;
using HomeAI.Shared.Results;
using HomeAI.TestSupport;
using HomeAI.TestSupport.Devices;
using Microsoft.Extensions.Logging.Abstractions;

namespace HomeAI.UnitTests.Devices;

public sealed class DeviceControlHubTests
{
    [Fact]
    public async Task Executes_valid_command_and_verifies_state()
    {
        var ct = TestContext.Current.CancellationToken;
        var harness = new Harness();
        var light = harness.AddDevice(DeviceType.Light);
        harness.ApplyPowerOn(light.Id);

        var result = await harness.Hub.ExecuteAsync(
            Command(light.Id, Capability.Power, "on"),
            new CommandContext(ActorType.User),
            ct);

        Assert.Equal(CommandStatus.Succeeded, result.Status);
        Assert.Single(harness.Adapter.Commands);
        Assert.Single(harness.Audit.Records);
        Assert.Equal(CommandStatus.Succeeded, harness.Audit.Records[0].Status);
    }

    [Fact]
    public async Task Rejects_invalid_parameters_without_calling_adapter()
    {
        var ct = TestContext.Current.CancellationToken;
        var harness = new Harness();
        var light = harness.AddDevice(DeviceType.Light);

        var result = await harness.Hub.ExecuteAsync(
            Command(light.Id, Capability.Brightness, "set", ("value", 200)),
            new CommandContext(ActorType.User),
            ct);

        Assert.Equal(CommandStatus.Rejected, result.Status);
        Assert.Equal(ErrorCodes.DeviceCommandInvalid, result.ErrorCode);
        Assert.Empty(harness.Adapter.Commands);
        Assert.Single(harness.Audit.Records);
    }

    [Fact]
    public async Task Ai_stove_power_on_requires_confirmation()
    {
        var ct = TestContext.Current.CancellationToken;
        var harness = new Harness();
        var stove = harness.AddDevice(DeviceType.Stove);

        var result = await harness.Hub.ExecuteAsync(
            Command(stove.Id, Capability.Power, "on"),
            new CommandContext(ActorType.Ai),
            ct);

        Assert.Equal(CommandStatus.Rejected, result.Status);
        Assert.Equal(ErrorCodes.SafetyConfirmationRequired, result.ErrorCode);
        Assert.Empty(harness.Adapter.Commands);
    }

    [Fact]
    public async Task Returns_offline_without_calling_adapter()
    {
        var ct = TestContext.Current.CancellationToken;
        var harness = new Harness();
        var light = harness.AddDevice(DeviceType.Light, online: false);

        var result = await harness.Hub.ExecuteAsync(
            Command(light.Id, Capability.Power, "on"),
            new CommandContext(ActorType.User),
            ct);

        Assert.Equal(CommandStatus.Offline, result.Status);
        Assert.Empty(harness.Adapter.Commands);
    }

    [Fact]
    public async Task Reports_unverified_when_state_does_not_change()
    {
        var ct = TestContext.Current.CancellationToken;
        var harness = new Harness();
        var light = harness.AddDevice(DeviceType.Light);

        var result = await harness.Hub.ExecuteAsync(
            Command(light.Id, Capability.Power, "on"),
            new CommandContext(ActorType.User),
            ct);

        Assert.Equal(CommandStatus.Unverified, result.Status);
        Assert.Equal(ErrorCodes.DeviceVerificationFailed, result.ErrorCode);
        Assert.Single(harness.Adapter.Commands);
    }

    [Fact]
    public async Task Reports_timeout_when_adapter_does_not_finish()
    {
        var ct = TestContext.Current.CancellationToken;
        var harness = new Harness();
        var light = harness.AddDevice(DeviceType.Light);

        harness.Adapter.ExecuteAsyncHandler = async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return AdapterCommandResult.Ok();
        };

        var result = await harness.Hub.ExecuteAsync(
            Command(light.Id, Capability.Power, "on"),
            new CommandContext(ActorType.User),
            ct);

        Assert.Equal(CommandStatus.Timeout, result.Status);
        Assert.Equal(ErrorCodes.DeviceCommandTimeout, result.ErrorCode);
    }

    [Fact]
    public async Task Second_command_with_same_id_hits_idempotency_cache()
    {
        var ct = TestContext.Current.CancellationToken;
        var harness = new Harness();
        var light = harness.AddDevice(DeviceType.Light);
        harness.ApplyPowerOn(light.Id);
        var commandId = Guid.NewGuid();

        var first = await harness.Hub.ExecuteAsync(
            Command(light.Id, Capability.Power, "on"),
            new CommandContext(ActorType.User, CommandId: commandId),
            ct);

        var second = await harness.Hub.ExecuteAsync(
            Command(light.Id, Capability.Power, "on"),
            new CommandContext(ActorType.User, CommandId: commandId),
            ct);

        Assert.Equal(CommandStatus.Succeeded, first.Status);
        Assert.Equal(CommandStatus.Succeeded, second.Status);
        Assert.True(second.IdempotentHit);
        Assert.Single(harness.Adapter.Commands);
    }

    [Fact]
    public async Task Plan_executes_steps_in_order()
    {
        var ct = TestContext.Current.CancellationToken;
        var harness = new Harness();
        var first = harness.AddDevice(DeviceType.Light);
        var second = harness.AddDevice(DeviceType.Light);
        harness.ApplyPowerOn(first.Id);
        harness.ApplyPowerOn(second.Id);

        var plan = new ExecutionPlan([
            new PlanStep(1, first.Id, Capability.Power, "on", Params(), ContinueOnError: false),
            new PlanStep(2, second.Id, Capability.Power, "on", Params(), ContinueOnError: false)
        ]);

        var result = await harness.Hub.ExecutePlanAsync(plan, new CommandContext(ActorType.User), ct);

        Assert.True(result.Success);
        Assert.Equal(2, result.Steps.Count);
        Assert.Equal(2, harness.Adapter.Commands.Count);
        Assert.All(result.Steps, step => Assert.Equal(CommandStatus.Succeeded, step.Result.Status));
    }

    [Fact]
    public async Task Plan_stops_and_marks_remaining_as_not_run()
    {
        var ct = TestContext.Current.CancellationToken;
        var harness = new Harness();
        var first = harness.AddDevice(DeviceType.Light);
        var second = harness.AddDevice(DeviceType.Light);
        var firstExternal = harness.ExternalId(first.Id);
        harness.Adapter.ExecuteHandler = command =>
            command.ExternalId == firstExternal
                ? AdapterCommandResult.Fail(ErrorCodes.DeviceAdapterError, "模拟失败")
                : AdapterCommandResult.Ok();

        var plan = new ExecutionPlan([
            new PlanStep(1, first.Id, Capability.Power, "on", Params(), ContinueOnError: false),
            new PlanStep(2, second.Id, Capability.Power, "on", Params(), ContinueOnError: true)
        ]);

        var result = await harness.Hub.ExecutePlanAsync(plan, new CommandContext(ActorType.User), ct);

        Assert.False(result.Success);
        Assert.Equal(CommandStatus.Failed, result.Steps[0].Result.Status);
        Assert.Equal(CommandStatus.NotRun, result.Steps[1].Result.Status);
        Assert.Single(harness.Adapter.Commands);
    }

    [Fact]
    public async Task Plan_validation_rejects_duplicate_device_capability()
    {
        var ct = TestContext.Current.CancellationToken;
        var harness = new Harness();
        var light = harness.AddDevice(DeviceType.Light);

        var plan = new ExecutionPlan([
            new PlanStep(1, light.Id, Capability.Power, "on", Params()),
            new PlanStep(2, light.Id, Capability.Power, "off", Params())
        ]);

        var result = await harness.Hub.ExecutePlanAsync(plan, new CommandContext(ActorType.User), ct);

        Assert.False(result.Success);
        Assert.NotNull(result.ValidationErrors);
        Assert.Contains(result.ValidationErrors, error => error.Code == ErrorCodes.PlanInvalid);
        Assert.Empty(harness.Adapter.Commands);
    }

    [Fact]
    public async Task Lock_unlock_requires_confirmation()
    {
        var ct = TestContext.Current.CancellationToken;
        var harness = new Harness();
        var lockDevice = harness.AddDevice(DeviceType.Lock);

        var result = await harness.Hub.ExecuteAsync(
            Command(lockDevice.Id, Capability.LockState, "unlock"),
            new CommandContext(ActorType.Ai),
            ct);

        Assert.Equal(CommandStatus.Rejected, result.Status);
        Assert.Equal(ErrorCodes.SafetyConfirmationRequired, result.ErrorCode);
        Assert.Empty(harness.Adapter.Commands);
    }

    private static DeviceCommand Command(
        Guid deviceId,
        Capability capability,
        string action,
        params (string Key, object? Value)[] parameters)
        => new(deviceId, capability, action, Params(parameters));

    private static IReadOnlyDictionary<string, object?> Params(
        params (string Key, object? Value)[] parameters)
        => parameters.ToDictionary(item => item.Key, item => item.Value);

    private sealed class Harness
    {
        private readonly Dictionary<string, Guid> _externalIds = new();
        private readonly HashSet<string> _autoPowerOn = new();

        public Harness()
        {
            Clock = new FakeClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
            Adapter = new FakeDeviceAdapter();
            Catalog = new InMemoryDeviceCatalog();
            Audit = new InMemoryDeviceCommandAuditStore();
            States = new DeviceStateStore();

            var capabilityValidator = new CapabilityValidator(CapabilityCatalog.Default);
            var safetyPolicy = new SafetyPolicy();
            var planValidator = new PlanValidator(Catalog, capabilityValidator, safetyPolicy);

            Hub = new DeviceControlHub(
                Catalog,
                new DeviceAdapterRegistry([Adapter]),
                capabilityValidator,
                safetyPolicy,
                States,
                new CommandVerifier(States),
                Audit,
                new CommandIdempotencyCache(Clock),
                Clock,
                new SequentialIdGenerator(),
                planValidator,
                NullLogger<DeviceControlHub>.Instance,
                commandTimeout: TimeSpan.FromMilliseconds(200),
                verifyTimeout: TimeSpan.FromMilliseconds(100));
        }

        public FakeClock Clock { get; }

        public FakeDeviceAdapter Adapter { get; }

        public InMemoryDeviceCatalog Catalog { get; }

        public InMemoryDeviceCommandAuditStore Audit { get; }

        public DeviceStateStore States { get; }

        public DeviceControlHub Hub { get; }

        public Guid HomeId { get; } = Guid.NewGuid();

        public DeviceDescriptor AddDevice(DeviceType deviceType, bool online = true)
        {
            var id = Guid.NewGuid();
            var externalId = $"fake.{deviceType.ToString().ToLowerInvariant()}.{id:N}";
            var device = new DeviceDescriptor(
                externalId,
                deviceType.ToString(),
                deviceType,
                Brand: null,
                CapabilityCatalog.Default.Describe(deviceType),
                Id: id,
                HomeId: HomeId,
                AdapterKey: Adapter.AdapterKey);

            Catalog.Add(device);
            _externalIds[externalId] = id;
            States.Apply(new DeviceState(
                id,
                online,
                new Dictionary<Capability, object?>(),
                Clock.UtcNow,
                "test"));

            return device;
        }

        public string ExternalId(Guid deviceId)
            => _externalIds.Single(item => item.Value == deviceId).Key;

        public void ApplyPowerOn(Guid deviceId)
        {
            _autoPowerOn.Add(ExternalId(deviceId));
            Adapter.ExecuteHandler = command =>
            {
                if (_autoPowerOn.Contains(command.ExternalId))
                {
                    var id = _externalIds[command.ExternalId];
                    States.Apply(new DeviceState(
                        id,
                        true,
                        new Dictionary<Capability, object?> { [Capability.Power] = "on" },
                        Clock.UtcNow,
                        "fake"));
                }

                return AdapterCommandResult.Ok();
            };
        }
    }
}
