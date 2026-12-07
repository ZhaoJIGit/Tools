using System.Text.Json;
using HomeAI.Devices.Abstractions;
using HomeAI.Devices.Capabilities;
using HomeAI.Devices.Models;
using HomeAI.Devices.Safety;
using HomeAI.Domain.Enums;
using HomeAI.Shared.Ids;
using HomeAI.Shared.Results;
using HomeAI.Shared.Time;
using Microsoft.Extensions.Logging;

namespace HomeAI.Devices.Control;

public sealed class DeviceControlHub : IDeviceControlHub
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IDeviceCatalog _catalog;
    private readonly IDeviceAdapterRegistry _adapters;
    private readonly ICapabilityValidator _capabilityValidator;
    private readonly ISafetyPolicy _safetyPolicy;
    private readonly IDeviceStateStore _stateStore;
    private readonly ICommandVerifier _verifier;
    private readonly IDeviceCommandAuditStore _auditStore;
    private readonly CommandIdempotencyCache _idempotency;
    private readonly IClock _clock;
    private readonly IIdGenerator _idGenerator;
    private readonly IPlanValidator _planValidator;
    private readonly ILogger<DeviceControlHub> _logger;
    private readonly TimeSpan _commandTimeout;
    private readonly TimeSpan _verifyTimeout;

    public DeviceControlHub(
        IDeviceCatalog catalog,
        IDeviceAdapterRegistry adapters,
        ICapabilityValidator capabilityValidator,
        ISafetyPolicy safetyPolicy,
        IDeviceStateStore stateStore,
        ICommandVerifier verifier,
        IDeviceCommandAuditStore auditStore,
        CommandIdempotencyCache idempotency,
        IClock clock,
        IIdGenerator idGenerator,
        IPlanValidator planValidator,
        ILogger<DeviceControlHub> logger,
        TimeSpan? commandTimeout = null,
        TimeSpan? verifyTimeout = null)
    {
        _catalog = catalog;
        _adapters = adapters;
        _capabilityValidator = capabilityValidator;
        _safetyPolicy = safetyPolicy;
        _stateStore = stateStore;
        _verifier = verifier;
        _auditStore = auditStore;
        _idempotency = idempotency;
        _clock = clock;
        _idGenerator = idGenerator;
        _planValidator = planValidator;
        _logger = logger;
        _commandTimeout = commandTimeout ?? TimeSpan.FromSeconds(10);
        _verifyTimeout = verifyTimeout ?? TimeSpan.FromSeconds(3);
    }

    public async Task<CommandResult> ExecuteAsync(
        DeviceCommand command,
        CommandContext context,
        CancellationToken cancellationToken = default)
    {
        var startedAt = _clock.UtcNow;
        var commandId = context.CommandId ?? _idGenerator.NewId();

        var device = await _catalog.FindAsync(command.DeviceId, cancellationToken);
        if (device is null)
        {
            return await CompleteAsync(
                command, context, commandId, startedAt, device: null,
                new CommandResult(CommandStatus.Rejected, command.DeviceId, command.Capability, command.Action,
                    ErrorCodes.DeviceNotFound, "设备不存在"));
        }

        if (!device.Enabled)
        {
            return await CompleteAsync(
                command, context, commandId, startedAt, device,
                new CommandResult(CommandStatus.Rejected, command.DeviceId, command.Capability, command.Action,
                    ErrorCodes.DeviceDisabled, $"设备「{device.Name}」已禁用"));
        }

        var validation = _capabilityValidator.Validate(
            device,
            command.Capability,
            command.Action,
            command.Parameters);

        if (!validation.IsValid)
        {
            return await CompleteAsync(
                command, context, commandId, startedAt, device,
                new CommandResult(CommandStatus.Rejected, command.DeviceId, command.Capability, command.Action,
                    validation.ErrorCode, validation.Message));
        }

        var safety = _safetyPolicy.Evaluate(
            device,
            command.Capability,
            command.Action,
            command.Parameters,
            new SafetyContext(context.Actor, context.IsNight, context.IsAway, context.UserConfirmed));

        if (safety.Outcome == SafetyOutcome.Denied)
        {
            return await CompleteAsync(
                command, context, commandId, startedAt, device,
                new CommandResult(CommandStatus.Rejected, command.DeviceId, command.Capability, command.Action,
                    ErrorCodes.SafetyDenied, safety.Reason));
        }

        if (safety.Outcome == SafetyOutcome.ConfirmationRequired && !context.UserConfirmed)
        {
            return await CompleteAsync(
                command, context, commandId, startedAt, device,
                new CommandResult(CommandStatus.Rejected, command.DeviceId, command.Capability, command.Action,
                    ErrorCodes.SafetyConfirmationRequired, safety.Reason));
        }

        var idempotencyKey = BuildIdempotencyKey(command, context);
        if (_idempotency.TryGet(idempotencyKey, out var cached))
        {
            return cached with { DurationMs = ElapsedMs(startedAt) };
        }

        var state = _stateStore.Get(command.DeviceId);
        if (state is null || !state.Online)
        {
            return await CompleteAsync(
                command, context, commandId, startedAt, device,
                new CommandResult(CommandStatus.Offline, command.DeviceId, command.Capability, command.Action,
                    ErrorCodes.DeviceOffline, $"设备「{device.Name}」当前离线"));
        }

        var adapter = _adapters.Find(device.AdapterKey);
        if (adapter is null)
        {
            return await CompleteAsync(
                command, context, commandId, startedAt, device,
                new CommandResult(CommandStatus.Failed, command.DeviceId, command.Capability, command.Action,
                    ErrorCodes.DeviceAdapterError, $"未找到设备适配器：{device.AdapterKey}"));
        }

        AdapterCommandResult adapterResult;

        using (var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            timeoutCts.CancelAfter(_commandTimeout);

            try
            {
                adapterResult = await adapter.ExecuteAsync(
                    new AdapterCommand(
                        device.ExternalId,
                        commandId,
                        command.Capability,
                        command.Action,
                        command.Parameters),
                    timeoutCts.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return await CompleteAsync(
                    command, context, commandId, startedAt, device,
                    new CommandResult(CommandStatus.Timeout, command.DeviceId, command.Capability, command.Action,
                        ErrorCodes.DeviceCommandTimeout, "设备命令超时"));
            }
            catch (OperationCanceledException)
            {
                return await CompleteAsync(
                    command, context, commandId, startedAt, device,
                    new CommandResult(CommandStatus.Cancelled, command.DeviceId, command.Capability, command.Action,
                        ErrorCodes.DeviceCommandCancelled, "设备命令已取消"));
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "设备适配器执行异常 {DeviceId}", command.DeviceId);

                return await CompleteAsync(
                    command, context, commandId, startedAt, device,
                    new CommandResult(CommandStatus.Failed, command.DeviceId, command.Capability, command.Action,
                        ErrorCodes.DeviceAdapterError, "设备适配器执行异常"));
            }
        }

        if (!adapterResult.Success)
        {
            var status = adapterResult.ErrorCode switch
            {
                ErrorCodes.DeviceCommandTimeout => CommandStatus.Timeout,
                ErrorCodes.DeviceOffline => CommandStatus.Offline,
                ErrorCodes.DeviceAdapterInvalidCommand => CommandStatus.Rejected,
                _ => CommandStatus.Failed
            };

            return await CompleteAsync(
                command, context, commandId, startedAt, device,
                new CommandResult(status, command.DeviceId, command.Capability, command.Action,
                    adapterResult.ErrorCode, adapterResult.ErrorMessage));
        }

        // 命令成功后从适配器回读状态，保证执行后验证基于真实值。
        try
        {
            var snapshot = await adapter.GetStateAsync(device.ExternalId, cancellationToken);
            _stateStore.Apply(new DeviceState(
                device.Id,
                snapshot.Online,
                snapshot.Values,
                snapshot.LastUpdated,
                "adapter"));
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "设备命令后回读状态失败 {DeviceId}", device.Id);
        }

        var expected = GetExpectedValue(command);
        VerificationResult verification;

        try
        {
            verification = expected is null
                ? new VerificationResult(true, null, _stateStore.Get(command.DeviceId))
                : await _verifier.WaitAsync(
                    command.DeviceId,
                    command.Capability,
                    expected,
                    _verifyTimeout,
                    cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return await CompleteAsync(
                command, context, commandId, startedAt, device,
                new CommandResult(CommandStatus.Cancelled, command.DeviceId, command.Capability, command.Action,
                    ErrorCodes.DeviceCommandCancelled, "设备命令已取消"));
        }

        var finalResult = verification.Matched
            ? new CommandResult(
                CommandStatus.Succeeded,
                command.DeviceId,
                command.Capability,
                command.Action,
                ObservedValues: verification.State?.Values)
            : new CommandResult(
                CommandStatus.Unverified,
                command.DeviceId,
                command.Capability,
                command.Action,
                ErrorCodes.DeviceVerificationFailed,
                "命令已下发，但未确认达到目标状态",
                verification.State?.Values);

        if (finalResult.Status is CommandStatus.Succeeded or CommandStatus.Unverified)
        {
            _idempotency.Set(idempotencyKey, finalResult);
        }

        return await CompleteAsync(command, context, commandId, startedAt, device, finalResult);
    }

    public async Task<PlanResult> ExecutePlanAsync(
        ExecutionPlan plan,
        CommandContext context,
        CancellationToken cancellationToken = default)
    {
        var validation = await _planValidator.ValidateAsync(plan, context, cancellationToken);
        if (!validation.IsValid)
        {
            return new PlanResult(false, [], validation.Errors);
        }

        var results = new List<PlanStepResult>();
        var stop = false;

        for (var index = 0; index < plan.Steps.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var step = plan.Steps[index];

            if (stop)
            {
                results.Add(new PlanStepResult(
                    index,
                    step.DeviceId,
                    new CommandResult(
                        CommandStatus.NotRun,
                        step.DeviceId,
                        step.Capability,
                        step.Action,
                        ErrorCodes.DeviceCommandCancelled,
                        "前序步骤失败，未执行")));
                continue;
            }

            var result = await ExecuteAsync(
                new DeviceCommand(step.DeviceId, step.Capability, step.Action, step.Parameters),
                context,
                cancellationToken);

            results.Add(new PlanStepResult(index, step.DeviceId, result));

            if (!result.IsSuccess && !step.ContinueOnError)
            {
                stop = true;
            }
        }

        return new PlanResult(
            results.All(result => result.Result.Status == CommandStatus.Succeeded),
            results);
    }

    private async Task<CommandResult> CompleteAsync(
        DeviceCommand command,
        CommandContext context,
        Guid commandId,
        DateTimeOffset startedAt,
        DeviceDescriptor? device,
        CommandResult result)
    {
        var duration = ElapsedMs(startedAt);
        result = result with { DurationMs = duration };

        try
        {
            var parametersJson = JsonSerializer.Serialize(
                command.Parameters.OrderBy(item => item.Key).ToDictionary(item => item.Key, item => item.Value),
                JsonOptions);

            await _auditStore.RecordAsync(
                new DeviceCommandAuditRecord(
                    device?.HomeId ?? Guid.Empty,
                    command.DeviceId,
                    commandId,
                    command.Capability.ToString(),
                    command.Action,
                    parametersJson,
                    context.Actor,
                    context.ActorId,
                    result.Status,
                    result.ErrorCode,
                    startedAt,
                    _clock.UtcNow,
                    duration,
                    context.CorrelationId));
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "写入设备命令审计失败 {CommandId}", commandId);
        }

        return result;
    }

    private int ElapsedMs(DateTimeOffset startedAt)
        => (int)Math.Max(0, (_clock.UtcNow - startedAt).TotalMilliseconds);

    private static string BuildIdempotencyKey(DeviceCommand command, CommandContext context)
    {
        if (context.CommandId is { } commandId)
        {
            return $"cmd:{commandId:N}";
        }

        var parameters = JsonSerializer.Serialize(
            command.Parameters.OrderBy(item => item.Key).ToDictionary(item => item.Key, item => item.Value),
            JsonOptions);

        return $"device:{command.DeviceId:N}:{command.Capability}:{command.Action}:{parameters}";
    }

    private static object? GetExpectedValue(DeviceCommand command)
    {
        var action = command.Action.Trim().ToLowerInvariant();

        return command.Capability switch
        {
            Capability.Power => action switch
            {
                "on" or "turn_on" or "open" => "on",
                "off" or "turn_off" or "close" => "off",
                _ => GetParameter(command.Parameters, "value")
            },
            Capability.Playback => action switch
            {
                "play" or "playing" => "playing",
                "pause" or "paused" => "paused",
                "stop" or "stopped" => "stopped",
                _ => GetParameter(command.Parameters, "value")
            },
            Capability.LockState => action switch
            {
                "lock" or "locked" => "locked",
                "unlock" or "unlocked" => "unlocked",
                _ => GetParameter(command.Parameters, "value")
            },
            Capability.Color => null,
            Capability.Brightness => GetParameter(command.Parameters, "value", "brightness", "brightness_pct"),
            Capability.ColorTemperature => GetParameter(
                command.Parameters, "value", "kelvin", "color_temp_kelvin"),
            Capability.TargetTemperature => GetParameter(command.Parameters, "value", "temperature"),
            Capability.HvacMode => GetParameter(command.Parameters, "value", "mode", "hvac_mode"),
            Capability.FanMode => GetParameter(command.Parameters, "value", "mode", "fan_mode"),
            Capability.Position => GetParameter(command.Parameters, "value", "position"),
            Capability.Volume => GetParameter(command.Parameters, "value", "volume"),
            _ => GetParameter(command.Parameters, "value")
        };
    }

    private static object? GetParameter(
        IReadOnlyDictionary<string, object?> parameters,
        params string[] keys)
    {
        foreach (var key in keys)
        {
            if (parameters.TryGetValue(key, out var value) && value is not null)
            {
                return value;
            }
        }

        return null;
    }
}
