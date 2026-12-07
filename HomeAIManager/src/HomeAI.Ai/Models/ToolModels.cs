using System.Text.Json.Nodes;
using HomeAI.Domain.Enums;

namespace HomeAI.Ai.Models;

public sealed record ToolContext(
    Guid HomeId,
    Guid? ConversationId = null,
    ActorType Actor = ActorType.Ai,
    string? ActorId = null,
    string? CorrelationId = null,
    bool UserConfirmed = false,
    bool IsNight = false,
    bool IsAway = false);

public sealed record ToolError(
    string Code,
    string Message,
    IReadOnlyDictionary<string, string>? FieldErrors = null,
    bool Retryable = false);

public sealed record ToolMeta(int? Count = null, bool Truncated = false, bool Cached = false);

public sealed record ToolCallResult(
    bool Ok,
    JsonNode? Data = null,
    ToolError? Error = null,
    ToolMeta? Meta = null)
{
    public static ToolCallResult Success(JsonNode? data = null, ToolMeta? meta = null)
        => new(true, data, Meta: meta);

    public static ToolCallResult Failure(
        string code,
        string message,
        IReadOnlyDictionary<string, string>? fieldErrors = null,
        bool retryable = false)
        => new(false, null, new ToolError(code, message, fieldErrors, retryable));

    public static ToolCallResult Failure(ToolError error) => new(false, null, error);
}

/// <summary>
/// 工具参数错误；由注册表转换为 tool.invalid_arguments，而不是让对话中断。
/// </summary>
public sealed class ToolArgumentException : Exception
{
    public ToolArgumentException(string field, string message)
        : base(message)
    {
        Field = field;
        FieldErrors = new Dictionary<string, string> { [field] = message };
    }

    public ToolArgumentException(IReadOnlyDictionary<string, string> fieldErrors, string message)
        : base(message)
    {
        FieldErrors = fieldErrors;
        Field = fieldErrors.Keys.FirstOrDefault() ?? string.Empty;
    }

    public string Field { get; }

    public IReadOnlyDictionary<string, string> FieldErrors { get; }
}
