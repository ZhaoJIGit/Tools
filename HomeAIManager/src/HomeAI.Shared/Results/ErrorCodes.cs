namespace HomeAI.Shared.Results;

/// <summary>
/// 统一错误码。前端按码提示，日志与审计按码检索；不得随意改名。
/// </summary>
public static class ErrorCodes
{
    // 通用
    public const string ValidationFailed = "validation.failed";
    public const string NotFound = "not_found";
    public const string Conflict = "conflict";
    public const string ConcurrencyConflict = "concurrency.conflict";
    public const string Unauthorized = "auth.unauthorized";
    public const string Forbidden = "auth.forbidden";
    public const string InternalError = "internal.error";
    public const string DatabaseBusy = "database.busy";
    public const string FeatureNotAvailable = "feature.not_available";

    // 设备与控制
    public const string DeviceNotFound = "device.not_found";
    public const string DeviceOffline = "device.offline";
    public const string DeviceNotWritable = "device.not_writable";
    public const string DeviceCapabilityUnsupported = "device.capability_unsupported";
    public const string DeviceCapabilityReadOnly = "device.capability_read_only";
    public const string DeviceCommandInvalid = "device.command_invalid";
    public const string DeviceCommandTimeout = "device.command_timeout";
    public const string DeviceVerificationFailed = "device.verification_failed";
    public const string DeviceAdapterError = "device.adapter_error";
    public const string DeviceAdapterUnauthorized = "device.adapter_unauthorized";
    public const string DeviceAdapterInvalidCommand = "device.adapter_invalid_command";
    public const string DeviceCommandCancelled = "device.command_cancelled";
    public const string PlanInvalid = "plan.invalid";
    public const string PlanRequired = "plan.required";
    public const string SafetyDenied = "safety.denied";
    public const string SafetyConfirmationRequired = "safety.confirmation_required";
    public const string DeviceDisabled = "device.disabled";

    // AI / 工具
    public const string AiNotConfigured = "ai.not_configured";
    public const string AiUnauthorized = "ai.unauthorized";
    public const string AiRateLimited = "ai.rate_limited";
    public const string AiProviderUnavailable = "ai.provider_unavailable";
    public const string AiBadRequest = "ai.bad_request";
    public const string AiContextTooLong = "ai.context_too_long";
    public const string AiIterationLimit = "ai.iteration_limit";
    public const string AiCancelled = "ai.cancelled";
    public const string ToolNotFound = "tool.not_found";
    public const string ToolInvalidArguments = "tool.invalid_arguments";
    public const string ToolTimeout = "tool.timeout";
    public const string ToolExecutionFailed = "tool.execution_failed";
    public const string ToolSafetyDenied = "tool.safety_denied";

    // 场景 / 自动化
    public const string SceneNotFound = "scene.not_found";
    public const string SceneExecutionFailed = "scene.execution_failed";
    public const string AutomationNotFound = "automation.not_found";
    public const string AutomationCompileFailed = "automation.compile_failed";
    public const string AutomationDisabled = "automation.disabled";
}
