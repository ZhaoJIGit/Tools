using System.Diagnostics;
using System.Text.Json;
using HomeAI.Shared.Exceptions;
using HomeAI.Shared.Results;
using Microsoft.AspNetCore.Mvc;

namespace HomeAI.Api.Observability;

/// <summary>
/// 统一 ProblemDetails 构造与写出。错误码是稳定契约，title/detail 面向用户。
/// </summary>
public static class ApiProblemFactory
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static ProblemDetails Create(
        HttpContext context,
        int statusCode,
        string code,
        string title,
        string? detail = null,
        IReadOnlyDictionary<string, object?>? details = null)
    {
        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Type = $"https://httpstatuses.io/{statusCode}",
            Instance = context.Request.Path
        };

        problem.Extensions["code"] = code;
        problem.Extensions["correlationId"] = context.TraceIdentifier;
        problem.Extensions["traceId"] = Activity.Current?.Id ?? context.TraceIdentifier;

        if (details is { Count: > 0 })
        {
            problem.Extensions["details"] = details;
        }

        return problem;
    }

    public static ProblemDetails FromException(HttpContext context, AppException exception)
    {
        var problem = Create(
            context,
            exception.HttpStatus,
            exception.Code,
            TitleForStatus(exception.HttpStatus),
            exception.Message,
            exception.Details);

        if (exception is ValidationException validation && validation.FieldErrors is { Count: > 0 })
        {
            problem.Extensions["errors"] = validation.FieldErrors;
        }

        return problem;
    }

    public static async Task WriteAsync(
        HttpContext context,
        ProblemDetails problem,
        CancellationToken cancellationToken = default)
    {
        context.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/problem+json";

        await context.Response.WriteAsJsonAsync(
            problem,
            JsonOptions,
            "application/problem+json",
            cancellationToken);
    }

    public static string CodeForStatus(int statusCode) => statusCode switch
    {
        StatusCodes.Status401Unauthorized => ErrorCodes.Unauthorized,
        StatusCodes.Status403Forbidden => ErrorCodes.Forbidden,
        StatusCodes.Status404NotFound => ErrorCodes.NotFound,
        _ => "http.error"
    };

    public static string TitleForStatus(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => "请求参数有误",
        StatusCodes.Status401Unauthorized => "未认证",
        StatusCodes.Status403Forbidden => "操作被拒绝",
        StatusCodes.Status404NotFound => "资源不存在",
        StatusCodes.Status405MethodNotAllowed => "方法不允许",
        StatusCodes.Status409Conflict => "资源冲突",
        StatusCodes.Status422UnprocessableEntity => "请求无法处理",
        StatusCodes.Status429TooManyRequests => "请求过于频繁",
        StatusCodes.Status500InternalServerError => "服务器内部错误",
        StatusCodes.Status501NotImplemented => "功能暂不可用",
        StatusCodes.Status502BadGateway => "上游服务异常",
        StatusCodes.Status503ServiceUnavailable => "服务暂不可用",
        StatusCodes.Status504GatewayTimeout => "上游服务超时",
        _ => "请求处理失败"
    };
}
