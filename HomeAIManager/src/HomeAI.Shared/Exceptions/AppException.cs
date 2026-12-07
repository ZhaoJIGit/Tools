namespace HomeAI.Shared.Exceptions;

/// <summary>
/// 所有可预期失败的基类。HttpStatus 由 Api 层映射为 ProblemDetails。
/// </summary>
public class AppException : Exception
{
    public AppException(
        string code,
        string message,
        int httpStatus = 500,
        IReadOnlyDictionary<string, object?>? details = null,
        Exception? innerException = null)
        : base(message, innerException)
    {
        Code = code;
        HttpStatus = httpStatus;
        Details = details;
    }

    public string Code { get; }

    public int HttpStatus { get; }

    public IReadOnlyDictionary<string, object?>? Details { get; }
}
