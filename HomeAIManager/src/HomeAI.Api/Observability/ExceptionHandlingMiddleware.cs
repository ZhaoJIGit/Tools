using HomeAI.Shared.Exceptions;
using HomeAI.Shared.Results;
using Microsoft.Data.Sqlite;

namespace HomeAI.Api.Observability;

/// <summary>
/// 将可预期异常映射为 ProblemDetails；未知异常统一 500 且不泄漏内部信息。
/// </summary>
public sealed class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(
        RequestDelegate next,
        ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            _logger.LogInformation(
                "请求已取消 {Method} {Path}",
                context.Request.Method,
                context.Request.Path);
        }
        catch (AppException exception)
        {
            LogAppException(context, exception);

            if (!await TryWriteProblemAsync(context, exception))
            {
                throw;
            }
        }
        catch (SqliteException exception) when (exception.SqliteErrorCode is 5 or 6)
        {
            // SQLITE_BUSY / SQLITE_LOCKED：临时占用，返回 503 并提示重试。
            _logger.LogWarning(
                exception,
                "数据库繁忙 {Method} {Path}",
                context.Request.Method,
                context.Request.Path);

            var busy = new AppException(
                ErrorCodes.DatabaseBusy,
                "数据库繁忙，请稍后重试",
                StatusCodes.Status503ServiceUnavailable);

            if (!await TryWriteProblemAsync(context, busy, retryAfterSeconds: 1))
            {
                throw;
            }
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "未处理异常 {Method} {Path}",
                context.Request.Method,
                context.Request.Path);

            var internalError = new AppException(
                ErrorCodes.InternalError,
                "服务器内部错误",
                StatusCodes.Status500InternalServerError);

            if (!await TryWriteProblemAsync(context, internalError))
            {
                throw;
            }
        }
    }

    private void LogAppException(HttpContext context, AppException exception)
    {
        if (exception.HttpStatus >= StatusCodes.Status500InternalServerError)
        {
            _logger.LogError(
                exception,
                "请求失败 {Code} {Method} {Path}",
                exception.Code,
                context.Request.Method,
                context.Request.Path);
        }
        else
        {
            _logger.LogWarning(
                "请求被拒绝 {Code} {Status} {Method} {Path}: {Message}",
                exception.Code,
                exception.HttpStatus,
                context.Request.Method,
                context.Request.Path,
                exception.Message);
        }
    }

    private async Task<bool> TryWriteProblemAsync(
        HttpContext context,
        AppException exception,
        int? retryAfterSeconds = null)
    {
        if (context.Response.HasStarted)
        {
            return false;
        }

        context.Response.Clear();
        context.Response.Headers[CorrelationIdMiddleware.HeaderName] = context.TraceIdentifier;

        if (retryAfterSeconds is { } seconds)
        {
            context.Response.Headers.RetryAfter = seconds.ToString();
        }

        var problem = ApiProblemFactory.FromException(context, exception);
        await ApiProblemFactory.WriteAsync(context, problem, context.RequestAborted);
        return true;
    }
}
