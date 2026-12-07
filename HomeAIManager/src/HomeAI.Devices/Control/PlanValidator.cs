using HomeAI.Devices.Abstractions;
using HomeAI.Devices.Capabilities;
using HomeAI.Devices.Models;
using HomeAI.Devices.Safety;
using HomeAI.Domain.Enums;
using HomeAI.Shared.Results;

namespace HomeAI.Devices.Control;

public sealed class PlanValidator : IPlanValidator
{
    private const int MaxSteps = 10;

    private readonly IDeviceCatalog _catalog;
    private readonly ICapabilityValidator _capabilityValidator;
    private readonly ISafetyPolicy _safetyPolicy;

    public PlanValidator(
        IDeviceCatalog catalog,
        ICapabilityValidator capabilityValidator,
        ISafetyPolicy safetyPolicy)
    {
        _catalog = catalog;
        _capabilityValidator = capabilityValidator;
        _safetyPolicy = safetyPolicy;
    }

    public async Task<PlanValidationResult> ValidateAsync(
        ExecutionPlan plan,
        CommandContext context,
        CancellationToken cancellationToken = default)
    {
        var errors = new List<PlanValidationError>();

        if (plan.Steps.Count is < 1 or > MaxSteps)
        {
            errors.Add(new PlanValidationError(
                -1,
                ErrorCodes.PlanInvalid,
                $"执行计划步骤数必须在 1–{MaxSteps} 之间"));
        }

        var seen = new HashSet<(Guid DeviceId, Capability Capability)>();

        for (var index = 0; index < plan.Steps.Count; index++)
        {
            var step = plan.Steps[index];

            if (step.Order < 0)
            {
                errors.Add(new PlanValidationError(
                    index,
                    ErrorCodes.PlanInvalid,
                    "步骤 Order 不能为负数"));
            }

            if (!seen.Add((step.DeviceId, step.Capability)))
            {
                errors.Add(new PlanValidationError(
                    index,
                    ErrorCodes.PlanInvalid,
                    "同一设备的能力不能在计划中重复写入"));
            }

            var device = await _catalog.FindAsync(step.DeviceId, cancellationToken);
            if (device is null)
            {
                errors.Add(new PlanValidationError(
                    index,
                    ErrorCodes.DeviceNotFound,
                    $"设备不存在：{step.DeviceId}"));
                continue;
            }

            if (!device.Enabled)
            {
                errors.Add(new PlanValidationError(
                    index,
                    ErrorCodes.DeviceDisabled,
                    $"设备「{device.Name}」已禁用"));
                continue;
            }

            var validation = _capabilityValidator.Validate(
                device,
                step.Capability,
                step.Action,
                step.Parameters);

            if (!validation.IsValid)
            {
                errors.Add(new PlanValidationError(
                    index,
                    validation.ErrorCode ?? ErrorCodes.ValidationFailed,
                    validation.Message ?? "参数校验失败"));
                continue;
            }

            var safety = _safetyPolicy.Evaluate(
                device,
                step.Capability,
                step.Action,
                step.Parameters,
                new SafetyContext(context.Actor, context.IsNight, context.IsAway, context.UserConfirmed));

            switch (safety.Outcome)
            {
                case SafetyOutcome.Denied:
                    errors.Add(new PlanValidationError(
                        index,
                        ErrorCodes.SafetyDenied,
                        safety.Reason ?? "安全策略拒绝该步骤"));
                    break;
                case SafetyOutcome.ConfirmationRequired when !context.UserConfirmed:
                    errors.Add(new PlanValidationError(
                        index,
                        ErrorCodes.SafetyConfirmationRequired,
                        safety.Reason ?? "该步骤需要用户确认"));
                    break;
            }
        }

        return errors.Count == 0
            ? PlanValidationResult.Ok()
            : PlanValidationResult.Fail(errors.ToArray());
    }
}
