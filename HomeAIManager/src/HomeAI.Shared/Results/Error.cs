namespace HomeAI.Shared.Results;

/// <summary>
/// 可序列化的业务错误。code 是稳定契约，message 面向用户/模型，details 用于字段级错误。
/// </summary>
public sealed record Error(
    string Code,
    string Message,
    IReadOnlyDictionary<string, object?>? Details = null)
{
    public static Error Create(string code, string message, IReadOnlyDictionary<string, object?>? details = null)
        => new(code, message, details);

    public override string ToString() => $"{Code}: {Message}";
}
