using HomeAI.Automation.Scenes;
using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;
using HomeAI.Shared.Exceptions;

namespace HomeAI.Api.Endpoints;

public static class SceneEndpoints
{
    public static IEndpointRouteBuilder MapSceneEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/scenes");

        group.MapGet("/", GetScenesAsync);
        group.MapGet("/{sceneId:guid}", GetSceneAsync);
        group.MapPost("/", CreateAsync);
        group.MapPut("/{sceneId:guid}", UpdateAsync);
        group.MapDelete("/{sceneId:guid}", DeleteAsync);
        group.MapPost("/{sceneId:guid}/execute", ExecuteAsync);

        return app;
    }

    private static async Task<IResult> GetScenesAsync(
        Guid homeId,
        ISceneService scenes,
        CancellationToken cancellationToken)
    {
        var list = await scenes.ListAsync(homeId, cancellationToken);
        return Results.Ok(new { count = list.Count, scenes = list });
    }

    private static async Task<IResult> GetSceneAsync(
        Guid sceneId,
        Guid homeId,
        ISceneService scenes,
        CancellationToken cancellationToken)
    {
        var scene = await scenes.GetAsync(homeId, sceneId, cancellationToken);
        return scene is null
            ? throw new NotFoundException($"场景不存在：{sceneId}")
            : Results.Ok(scene);
    }

    private static async Task<IResult> CreateAsync(
        Guid homeId,
        SceneInput input,
        ISceneService scenes,
        CancellationToken cancellationToken)
    {
        var created = await scenes.CreateAsync(homeId, input, cancellationToken);
        return Results.Created($"/api/scenes/{created.Id}", created);
    }

    private static async Task<IResult> UpdateAsync(
        Guid sceneId,
        Guid homeId,
        SceneInput input,
        ISceneService scenes,
        CancellationToken cancellationToken)
    {
        var updated = await scenes.UpdateAsync(homeId, sceneId, input, cancellationToken);
        return updated is null
            ? throw new NotFoundException($"场景不存在：{sceneId}")
            : Results.Ok(updated);
    }

    private static async Task<IResult> DeleteAsync(
        Guid sceneId,
        Guid homeId,
        ISceneService scenes,
        CancellationToken cancellationToken)
    {
        var deleted = await scenes.DeleteAsync(homeId, sceneId, cancellationToken);
        return deleted ? Results.NoContent() : throw new ConflictException("内置场景或场景不存在，不能删除");
    }

    private static async Task<IResult> ExecuteAsync(
        Guid sceneId,
        Guid homeId,
        ISceneService scenes,
        CancellationToken cancellationToken)
    {
        var result = await scenes.ExecuteAsync(
            homeId,
            sceneId.ToString(),
            new CommandContext(ActorType.User, UserConfirmed: true),
            cancellationToken);

        return Results.Ok(result);
    }
}
