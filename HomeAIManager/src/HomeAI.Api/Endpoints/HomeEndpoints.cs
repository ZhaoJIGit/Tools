using HomeAI.HomeState.Abstractions;
using HomeAI.Infrastructure.Persistence;
using HomeAI.Shared.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HomeAI.Api.Endpoints;

public static class HomeEndpoints
{
    public static IEndpointRouteBuilder MapHomeEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/home", GetHomeAsync);
        app.MapGet("/api/home/status", GetStatusAsync);
        app.MapGet("/api/home/environment", GetEnvironmentAsync);
        return app;
    }

    private static async Task<IResult> GetStatusAsync(
        Guid homeId,
        IHomeStatusProvider status,
        CancellationToken cancellationToken)
        => Results.Ok(await status.GetAsync(homeId, cancellationToken));

    private static async Task<IResult> GetEnvironmentAsync(
        Guid homeId,
        Guid? roomId,
        IEnvironmentService environment,
        CancellationToken cancellationToken)
        => Results.Ok(await environment.GetAsync(homeId, roomId, cancellationToken));

    private static async Task<IResult> GetHomeAsync(
        HomeAIDbContext db,
        CancellationToken cancellationToken)
    {
        var home = await db.Homes
            .AsNoTracking()
            .OrderBy(item => item.Name)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException("尚未初始化家庭");

        var roomCount = await db.Rooms.CountAsync(room => room.HomeId == home.Id, cancellationToken);

        return Results.Ok(new
        {
            id = home.Id,
            name = home.Name,
            timeZone = home.TimeZone,
            roomCount
        });
    }
}
