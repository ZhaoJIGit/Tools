using HomeAI.Automation.Rules;
using HomeAI.Domain.Entities;
using HomeAI.Domain.Enums;
using HomeAI.Infrastructure.Persistence;
using HomeAI.Shared.Exceptions;
using Microsoft.EntityFrameworkCore;
using AutomationEntity = HomeAI.Domain.Entities.Automation;

namespace HomeAI.Api.Endpoints;

public sealed record AutomationRuleRequest(
    Guid HomeId,
    string Name,
    bool Enabled,
    int Priority,
    TriggerDefinition Trigger,
    ConditionNode? Conditions,
    List<ActionDefinition> Actions,
    bool ContinueOnError,
    int CooldownSeconds,
    int? MaxRunsPerHour,
    ConflictPolicy ConflictPolicy = ConflictPolicy.Skip);

public static class AutomationEndpoints
{
    public static IEndpointRouteBuilder MapAutomationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/automations");

        group.MapGet("/", GetListAsync);
        group.MapGet("/runs", GetRunsAsync);
        group.MapPost("/", CreateAsync);
        group.MapPut("/{id:guid}", UpdateAsync);
        group.MapPost("/{id:guid}/toggle", ToggleAsync);
        group.MapDelete("/{id:guid}", DeleteAsync);

        return app;
    }

    private static async Task<IResult> GetListAsync(
        Guid homeId,
        HomeAIDbContext db,
        CancellationToken cancellationToken)
    {
        var rules = await db.Automations.AsNoTracking()
            .Where(rule => rule.HomeId == homeId)
            .OrderBy(rule => rule.Name)
            .ToListAsync(cancellationToken);

        return Results.Ok(rules.Select(ToView));
    }

    private static async Task<IResult> CreateAsync(
        AutomationRuleRequest request,
        HomeAIDbContext db,
        IAutomationEngine engine,
        CancellationToken cancellationToken)
    {
        Validate(request);

        var entity = new AutomationEntity
        {
            HomeId = request.HomeId,
            Name = request.Name.Trim(),
            Enabled = request.Enabled,
            Priority = Math.Clamp(request.Priority, 0, 100),
            ConflictPolicy = request.ConflictPolicy,
            TriggerJson = AutomationJson.Serialize(request.Trigger),
            ConditionsJson = request.Conditions is null ? null : AutomationJson.Serialize(request.Conditions),
            ActionsJson = AutomationJson.Serialize(request.Actions),
            ContinueOnError = request.ContinueOnError,
            CooldownSeconds = Math.Max(0, request.CooldownSeconds),
            MaxRunsPerHour = request.MaxRunsPerHour
        };

        db.Automations.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        await engine.ReloadAsync(cancellationToken);

        return Results.Created($"/api/automations/{entity.Id}", ToView(entity));
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        AutomationRuleRequest request,
        HomeAIDbContext db,
        IAutomationEngine engine,
        CancellationToken cancellationToken)
    {
        Validate(request);

        var entity = await db.Automations.FirstOrDefaultAsync(rule => rule.Id == id, cancellationToken)
            ?? throw new NotFoundException($"自动化规则不存在：{id}");

        entity.Name = request.Name.Trim();
        entity.Enabled = request.Enabled;
        entity.Priority = Math.Clamp(request.Priority, 0, 100);
        entity.ConflictPolicy = request.ConflictPolicy;
        entity.TriggerJson = AutomationJson.Serialize(request.Trigger);
        entity.ConditionsJson = request.Conditions is null ? null : AutomationJson.Serialize(request.Conditions);
        entity.ActionsJson = AutomationJson.Serialize(request.Actions);
        entity.ContinueOnError = request.ContinueOnError;
        entity.CooldownSeconds = Math.Max(0, request.CooldownSeconds);
        entity.MaxRunsPerHour = request.MaxRunsPerHour;

        await db.SaveChangesAsync(cancellationToken);
        await engine.ReloadAsync(cancellationToken);
        return Results.Ok(ToView(entity));
    }

    private static async Task<IResult> ToggleAsync(
        Guid id,
        HomeAIDbContext db,
        IAutomationEngine engine,
        CancellationToken cancellationToken)
    {
        var entity = await db.Automations.FirstOrDefaultAsync(rule => rule.Id == id, cancellationToken)
            ?? throw new NotFoundException($"自动化规则不存在：{id}");

        entity.Enabled = !entity.Enabled;
        await db.SaveChangesAsync(cancellationToken);
        await engine.ReloadAsync(cancellationToken);
        return Results.Ok(ToView(entity));
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        HomeAIDbContext db,
        IAutomationEngine engine,
        CancellationToken cancellationToken)
    {
        var entity = await db.Automations.FirstOrDefaultAsync(rule => rule.Id == id, cancellationToken)
            ?? throw new NotFoundException($"自动化规则不存在：{id}");

        entity.IsDeleted = true;
        entity.DeletedAt = DateTimeOffset.UtcNow;
        entity.Enabled = false;
        await db.SaveChangesAsync(cancellationToken);
        await engine.ReloadAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> GetRunsAsync(
        Guid homeId,
        HomeAIDbContext db,
        CancellationToken cancellationToken)
    {
        var automationIds = await db.Automations
            .Where(rule => rule.HomeId == homeId)
            .Select(rule => rule.Id)
            .ToListAsync(cancellationToken);

        var runs = await db.AutomationRuns.AsNoTracking()
            .Where(run => automationIds.Contains(run.AutomationId))
            .ToListAsync(cancellationToken);

        return Results.Ok(runs
            .OrderByDescending(run => run.TriggeredAt)
            .Take(100)
            .Select(run => new AutomationRunSummary
        {
            Id = run.Id,
            AutomationId = run.AutomationId,
            TriggeredAt = run.TriggeredAt,
            FinishedAt = run.FinishedAt,
            Status = run.Status.ToString(),
            SkipReason = run.SkipReason,
            DurationMs = run.DurationMs,
            TriggerSnapshotJson = run.TriggerSnapshotJson,
            ConditionResultJson = run.ConditionResultJson,
            ActionResultJson = run.ActionResultJson
        }));
    }

    private static object ToView(AutomationEntity entity) => new
    {
        id = entity.Id,
        homeId = entity.HomeId,
        name = entity.Name,
        enabled = entity.Enabled,
        priority = entity.Priority,
        conflictPolicy = entity.ConflictPolicy.ToString(),
        trigger = AutomationJson.Deserialize<TriggerDefinition>(entity.TriggerJson),
        conditions = AutomationJson.Deserialize<ConditionNode>(entity.ConditionsJson),
        actions = AutomationJson.Deserialize<List<ActionDefinition>>(entity.ActionsJson),
        continueOnError = entity.ContinueOnError,
        cooldownSeconds = entity.CooldownSeconds,
        maxRunsPerHour = entity.MaxRunsPerHour
    };

    private static void Validate(AutomationRuleRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
        {
            throw new ValidationException("规则名称不能为空");
        }

        if (request.Trigger is null)
        {
            throw new ValidationException("触发器不能为空");
        }

        if (request.Actions is not { Count: > 0 })
        {
            throw new ValidationException("至少需要一个动作");
        }

        if (request.Trigger.Type is not ("device_state" or "numeric" or "time" or "scene"))
        {
            throw new ValidationException($"不支持的触发器类型：{request.Trigger.Type}");
        }
    }
}
