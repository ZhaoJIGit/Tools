using HomeAI.Ai.Abstractions;
using HomeAI.Ai.Agent;
using HomeAI.Shared.Exceptions;

namespace HomeAI.Api.Endpoints;

public static class ConfirmationEndpoints
{
    public static IEndpointRouteBuilder MapConfirmationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/confirmations");

        group.MapGet("/{token:guid}", GetAsync);
        group.MapPost("/{token:guid}/confirm", ConfirmAsync);
        group.MapPost("/{token:guid}/reject", RejectAsync);

        return app;
    }

    private static IResult GetAsync(Guid token, ConfirmationService confirmations)
        => confirmations.Get(token) is { } snapshot
            ? Results.Ok(ToView(snapshot))
            : throw new NotFoundException($"确认令牌不存在：{token}");

    private static async Task<IResult> ConfirmAsync(
        Guid token,
        ConfirmationService confirmations,
        IToolRegistry tools,
        CancellationToken cancellationToken)
    {
        var execution = await confirmations.ConfirmAsync(token, tools, cancellationToken)
            ?? throw new NotFoundException($"确认令牌不存在：{token}");

        return Results.Ok(new
        {
            status = execution.Status.ToString(),
            ok = execution.Ok,
            errorCode = execution.ErrorCode,
            errorMessage = execution.ErrorMessage,
            result = execution.Result
        });
    }

    private static IResult RejectAsync(Guid token, ConfirmationService confirmations)
        => confirmations.Reject(token) is { } snapshot
            ? Results.Ok(ToView(snapshot))
            : throw new NotFoundException($"确认令牌不存在：{token}");

    private static object ToView(ConfirmationSnapshot snapshot)
        => new
        {
            token = snapshot.Token,
            toolName = snapshot.ToolName,
            summary = snapshot.Summary,
            reason = snapshot.Reason,
            status = snapshot.Status.ToString(),
            createdAt = snapshot.CreatedAt,
            expiresAt = snapshot.ExpiresAt,
            ok = snapshot.Ok,
            errorCode = snapshot.ErrorCode,
            errorMessage = snapshot.ErrorMessage
        };
}
