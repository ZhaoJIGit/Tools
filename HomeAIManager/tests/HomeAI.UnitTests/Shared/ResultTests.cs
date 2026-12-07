using HomeAI.Shared.Results;

namespace HomeAI.UnitTests.Shared;

public sealed class ResultTests
{
    [Fact]
    public void Success_has_no_error()
    {
        var result = Result.Success();

        Assert.True(result.IsSuccess);
        Assert.False(result.IsFailure);
        Assert.Null(result.Error);
    }

    [Fact]
    public void Failure_requires_error()
    {
        var error = Error.Create("test.failed", "boom");

        var result = Result.Failure(error);

        Assert.False(result.IsSuccess);
        Assert.True(result.IsFailure);
        Assert.Same(error, result.Error);
    }

    [Fact]
    public void Failure_with_null_error_throws()
    {
        Assert.Throws<ArgumentNullException>(() => Result.Failure(null!));
        Assert.Throws<ArgumentNullException>(() => Result.Failure<int>(null!));
    }

    [Fact]
    public void Generic_result_preserves_error_instance()
    {
        var error = Error.Create("x", "y");

        var result = Result.Failure<string>(error);

        Assert.False(result.IsSuccess);
        Assert.Same(error, result.Error);
    }

    [Fact]
    public void Value_throws_when_failed()
    {
        var result = Result.Failure<int>(Error.Create("x", "y"));

        var ex = Assert.Throws<InvalidOperationException>(() => result.Value);
        Assert.Contains("x", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TryGetValue_returns_false_without_throwing()
    {
        var failed = Result.Failure<int>(Error.Create("x", "y"));

        Assert.False(failed.TryGetValue(out var value));
        Assert.Equal(0, value);

        var ok = Result.Success(42);
        Assert.True(ok.TryGetValue(out var okValue));
        Assert.Equal(42, okValue);
    }

    [Fact]
    public void Map_transforms_success_and_preserves_failure()
    {
        var ok = Result.Success(2).Map(x => x * 10);
        Assert.True(ok.IsSuccess);
        Assert.Equal(20, ok.Value);

        var failed = Result.Failure<int>(Error.Create("x", "y")).Map(x => x * 10);
        Assert.True(failed.IsFailure);
        Assert.Equal("x", failed.Error!.Code);
    }

    [Fact]
    public void Bind_chains_and_short_circuits()
    {
        var ok = Result.Success(2).Bind(x => Result.Success(x + 1));
        Assert.Equal(3, ok.Value);

        var failed = Result.Failure<int>(Error.Create("x", "y"))
            .Bind(x => Result.Success(x + 1));
        Assert.Equal("x", failed.Error!.Code);
    }

    [Fact]
    public void Implicit_conversion_wraps_value()
    {
        Result<string> result = "hello";

        Assert.True(result.IsSuccess);
        Assert.Equal("hello", result.Value);
    }
}
