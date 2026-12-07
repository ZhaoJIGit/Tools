using System.Diagnostics.CodeAnalysis;

namespace HomeAI.Shared.Results;

/// <summary>
/// 无值结果。成功或失败必须携带明确语义，禁止用 null 表示失败。
/// </summary>
public class Result
{
    protected Result(bool isSuccess, Error? error)
    {
        if (isSuccess && error is not null)
        {
            throw new ArgumentException("成功结果不能携带错误", nameof(error));
        }

        if (!isSuccess && error is null)
        {
            throw new ArgumentException("失败结果必须携带错误", nameof(error));
        }

        IsSuccess = isSuccess;
        Error = error;
    }

    public bool IsSuccess { get; }

    public bool IsFailure => !IsSuccess;

    public Error? Error { get; }

    public static Result Success() => new(true, null);

    public static Result Failure(Error error) => new(false, error ?? throw new ArgumentNullException(nameof(error)));

    public static Result<T> Success<T>(T value) => new(value, true, null);

    public static Result<T> Failure<T>(Error error) => new(default, false, error ?? throw new ArgumentNullException(nameof(error)));
}

/// <summary>
/// 带值结果。失败时访问 <see cref="Value"/> 会抛出，防止静默使用 default 值。
/// </summary>
public sealed class Result<T> : Result
{
    private readonly T? _value;

    internal Result(T? value, bool isSuccess, Error? error)
        : base(isSuccess, error)
    {
        _value = value;
    }

    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException($"无法读取失败结果的值：{Error!.Code}");

    public bool TryGetValue([NotNullWhen(true)] out T? value)
    {
        value = _value;
        return IsSuccess;
    }

    public Result<TOut> Map<TOut>(Func<T, TOut> map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return IsSuccess ? Result.Success(map(_value!)) : Result.Failure<TOut>(Error!);
    }

    public Result<TOut> Bind<TOut>(Func<T, Result<TOut>> bind)
    {
        ArgumentNullException.ThrowIfNull(bind);
        return IsSuccess ? bind(_value!) : Result.Failure<TOut>(Error!);
    }

    public static implicit operator Result<T>(T value) => Success(value);
}
