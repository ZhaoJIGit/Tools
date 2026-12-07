using HomeAI.Shared.Exceptions;

namespace HomeAI.Devices.HomeAssistant.Protocol;

public sealed class HomeAssistantException : AppException
{
    public HomeAssistantException(
        string code,
        string message,
        int httpStatus = 502,
        bool retryable = false,
        int? upstreamStatus = null,
        Exception? innerException = null)
        : base(
            code,
            message,
            httpStatus,
            new Dictionary<string, object?>
            {
                ["adapter"] = "homeassistant",
                ["retryable"] = retryable,
                ["upstreamStatus"] = upstreamStatus
            },
            innerException)
    {
        Retryable = retryable;
    }

    public bool Retryable { get; }
}
