using System.Text.RegularExpressions;
using Serilog.Context;

namespace HomeAI.Api.Observability;

/// <summary>
/// 为每个请求建立关联 ID：优先使用合法的 X-Correlation-Id，否则生成。
/// 同时写入响应头、TraceIdentifier 与 Serilog LogContext。
/// </summary>
public sealed partial class CorrelationIdMiddleware
{
    public const string HeaderName = "X-Correlation-Id";

    private readonly RequestDelegate _next;

    public CorrelationIdMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = Resolve(context.Request.Headers[HeaderName].ToString());

        context.TraceIdentifier = correlationId;
        context.Response.Headers[HeaderName] = correlationId;

        using (LogContext.PushProperty("CorrelationId", correlationId))
        {
            await _next(context);
        }
    }

    private static string Resolve(string? incoming)
    {
        return !string.IsNullOrWhiteSpace(incoming) && CorrelationIdPattern().IsMatch(incoming)
            ? incoming
            : Guid.NewGuid().ToString("N");
    }

    [GeneratedRegex("^[A-Za-z0-9._-]{1,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex CorrelationIdPattern();
}
