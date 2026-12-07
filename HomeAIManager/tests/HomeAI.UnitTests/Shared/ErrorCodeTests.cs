using System.Reflection;
using HomeAI.Shared.Results;

namespace HomeAI.UnitTests.Shared;

public sealed class ErrorCodeTests
{
    [Fact]
    public void All_error_codes_are_non_empty_and_unique()
    {
        var codes = typeof(ErrorCodes)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToList();

        Assert.NotEmpty(codes);
        Assert.All(codes, code => Assert.False(string.IsNullOrWhiteSpace(code)));
        Assert.Equal(codes.Count, codes.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Error_codes_use_dotted_lowercase_convention()
    {
        var codes = typeof(ErrorCodes)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!);

        Assert.All(codes, code => Assert.Matches("^[a-z0-9_]+(\\.[a-z0-9_]+)*$", code));
    }
}
