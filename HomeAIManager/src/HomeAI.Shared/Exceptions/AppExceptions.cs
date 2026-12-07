using HomeAI.Shared.Results;

namespace HomeAI.Shared.Exceptions;

public sealed class ValidationException : AppException
{
    public ValidationException(string message, IReadOnlyDictionary<string, string>? fieldErrors = null)
        : base(
            ErrorCodes.ValidationFailed,
            message,
            400,
            fieldErrors?.ToDictionary(x => x.Key, x => (object?)x.Value))
    {
        FieldErrors = fieldErrors;
    }

    public IReadOnlyDictionary<string, string>? FieldErrors { get; }
}

public sealed class NotFoundException : AppException
{
    public NotFoundException(string message, IReadOnlyDictionary<string, object?>? details = null)
        : base(ErrorCodes.NotFound, message, 404, details)
    {
    }
}

public sealed class ConflictException : AppException
{
    public ConflictException(string message, string code = ErrorCodes.Conflict)
        : base(code, message, 409)
    {
    }
}

public sealed class DeviceOfflineException : AppException
{
    public DeviceOfflineException(Guid deviceId, string deviceName)
        : base(ErrorCodes.DeviceOffline, $"设备「{deviceName}」当前离线", 503, new Dictionary<string, object?>
        {
            ["deviceId"] = deviceId
        })
    {
    }
}

public sealed class CommandTimeoutException : AppException
{
    public CommandTimeoutException(string message, Exception? innerException = null)
        : base(ErrorCodes.DeviceCommandTimeout, message, 504, innerException: innerException)
    {
    }
}

public sealed class ProviderException : AppException
{
    public ProviderException(
        string code,
        string message,
        string? providerKey = null,
        bool retryable = false,
        Exception? innerException = null)
        : base(code, message, 502, new Dictionary<string, object?>
        {
            ["providerKey"] = providerKey,
            ["retryable"] = retryable
        }, innerException)
    {
        Retryable = retryable;
    }

    public bool Retryable { get; }
}

public sealed class ToolExecutionException : AppException
{
    public ToolExecutionException(string toolName, string message, Exception? innerException = null)
        : base(ErrorCodes.ToolExecutionFailed, message, 500, new Dictionary<string, object?>
        {
            ["tool"] = toolName
        }, innerException)
    {
    }
}

public sealed class SafetyViolationException : AppException
{
    public SafetyViolationException(string message, bool requiresConfirmation = false)
        : base(ErrorCodes.SafetyDenied, message, 403, new Dictionary<string, object?>
        {
            ["requiresConfirmation"] = requiresConfirmation
        })
    {
        RequiresConfirmation = requiresConfirmation;
    }

    public bool RequiresConfirmation { get; }
}

public sealed class FeatureNotAvailableException : AppException
{
    public FeatureNotAvailableException(string feature, string reason)
        : base(ErrorCodes.FeatureNotAvailable, $"功能「{feature}」当前不可用：{reason}", 501)
    {
    }
}
