using System.Text.Json;
using HomeAI.Api.Observability;
using HomeAI.Shared.Exceptions;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace HomeAI.IntegrationTests.Observability;

public sealed class ExceptionHandlingMiddlewareTests
{
    [Fact]
    public async Task Validation_exception_maps_to_problem_details_with_field_errors()
    {
        var middleware = new ExceptionHandlingMiddleware(
            _ => throw new ValidationException(
                "参数错误",
                new Dictionary<string, string> { ["brightness"] = "必须在 1-100 之间" }),
            NullLogger<ExceptionHandlingMiddleware>.Instance);

        var context = CreateContext();
        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);

        using var document = await ReadResponseAsync(context);
        var root = document.RootElement;

        Assert.Equal("validation.failed", root.GetProperty("code").GetString());
        Assert.Equal("corr-validation", root.GetProperty("correlationId").GetString());
        Assert.Equal(
            "必须在 1-100 之间",
            root.GetProperty("errors").GetProperty("brightness").GetString());
    }

    [Fact]
    public async Task Sqlite_busy_maps_to_retryable_service_unavailable()
    {
        var middleware = new ExceptionHandlingMiddleware(
            _ => throw new SqliteException("database is locked", 5),
            NullLogger<ExceptionHandlingMiddleware>.Instance);

        var context = CreateContext();
        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, context.Response.StatusCode);
        Assert.Equal("1", context.Response.Headers.RetryAfter.ToString());

        using var document = await ReadResponseAsync(context);
        Assert.Equal("database.busy", document.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Unexpected_exception_is_internal_error_without_leaking_details()
    {
        var middleware = new ExceptionHandlingMiddleware(
            _ => throw new InvalidOperationException("secret-internal-detail"),
            NullLogger<ExceptionHandlingMiddleware>.Instance);

        var context = CreateContext();
        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);

        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body);
        var body = await reader.ReadToEndAsync(TestContext.Current.CancellationToken);

        Assert.DoesNotContain("secret-internal-detail", body, StringComparison.Ordinal);

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        Assert.Equal("internal.error", root.GetProperty("code").GetString());
        Assert.Equal("服务器内部错误", root.GetProperty("detail").GetString());
    }

    private static DefaultHttpContext CreateContext()
    {
        var context = new DefaultHttpContext();
        context.TraceIdentifier = "corr-validation";
        context.Request.Path = "/api/test";
        context.Response.Body = new MemoryStream();
        return context;
    }

    private static async Task<JsonDocument> ReadResponseAsync(HttpContext context)
    {
        context.Response.Body.Position = 0;
        return await JsonDocument.ParseAsync(
            context.Response.Body,
            cancellationToken: TestContext.Current.CancellationToken);
    }
}
