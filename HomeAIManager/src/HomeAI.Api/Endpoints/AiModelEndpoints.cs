using HomeAI.Domain.Entities;
using HomeAI.Domain.Enums;
using HomeAI.Infrastructure.Persistence;
using HomeAI.Shared.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HomeAI.Api.Endpoints;

public sealed record AiModelRequest(
    string Name,
    string ProviderKey,
    string BaseUrl,
    string Model,
    string? ApiKeyEnvVar,
    double? Temperature,
    int? MaxTokens,
    string? ThinkingMode,
    string? ReasoningEffort,
    bool SupportsTools,
    bool Enabled);

public sealed record AiModelView(
    Guid Id,
    string Name,
    string ProviderKey,
    string BaseUrl,
    string Model,
    string? ApiKeyEnvVar,
    bool HasApiKey,
    double? Temperature,
    int? MaxTokens,
    string ThinkingMode,
    string? ReasoningEffort,
    bool SupportsTools,
    bool IsDefault,
    bool Enabled);

public static class AiModelEndpoints
{
    public static IEndpointRouteBuilder MapAiModelEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/ai-models");

        group.MapGet("/", GetListAsync);
        group.MapPost("/", CreateAsync);
        group.MapPut("/{id:guid}", UpdateAsync);
        group.MapPost("/{id:guid}/default", SetDefaultAsync);
        group.MapDelete("/{id:guid}", DeleteAsync);

        return app;
    }

    private static async Task<IResult> GetListAsync(
        HomeAIDbContext db,
        CancellationToken cancellationToken)
    {
        var models = await db.AiModelConfigs
            .AsNoTracking()
            .OrderByDescending(model => model.IsDefault)
            .ThenBy(model => model.Name)
            .ToListAsync(cancellationToken);

        return Results.Ok(models.Select(ToView));
    }

    private static async Task<IResult> CreateAsync(
        AiModelRequest request,
        HomeAIDbContext db,
        CancellationToken cancellationToken)
    {
        Validate(request);

        if (await db.AiModelConfigs.AnyAsync(model => model.Name == request.Name, cancellationToken))
        {
            throw new ConflictException($"模型名称已存在：{request.Name}");
        }

        var entity = new AiModelConfig
        {
            Name = request.Name.Trim(),
            ProviderKey = request.ProviderKey.Trim(),
            BaseUrl = request.BaseUrl.Trim(),
            Model = request.Model.Trim(),
            ApiKeyEnvVar = EmptyToNull(request.ApiKeyEnvVar),
            Temperature = request.Temperature,
            MaxTokens = request.MaxTokens,
            ThinkingMode = ParseThinkingMode(request.ThinkingMode),
            ReasoningEffort = EmptyToNull(request.ReasoningEffort),
            SupportsTools = request.SupportsTools,
            Enabled = request.Enabled
        };

        if (await db.AiModelConfigs.CountAsync(cancellationToken) == 0)
        {
            entity.IsDefault = true;
        }

        db.AiModelConfigs.Add(entity);
        await db.SaveChangesAsync(cancellationToken);

        return Results.Created($"/api/ai-models/{entity.Id}", ToView(entity));
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        AiModelRequest request,
        HomeAIDbContext db,
        CancellationToken cancellationToken)
    {
        Validate(request);

        var entity = await db.AiModelConfigs
            .FirstOrDefaultAsync(model => model.Id == id, cancellationToken)
            ?? throw new NotFoundException($"模型配置不存在：{id}");

        if (await db.AiModelConfigs.AnyAsync(
                model => model.Name == request.Name && model.Id != id,
                cancellationToken))
        {
            throw new ConflictException($"模型名称已存在：{request.Name}");
        }

        entity.Name = request.Name.Trim();
        entity.ProviderKey = request.ProviderKey.Trim();
        entity.BaseUrl = request.BaseUrl.Trim();
        entity.Model = request.Model.Trim();
        entity.ApiKeyEnvVar = EmptyToNull(request.ApiKeyEnvVar);
        entity.Temperature = request.Temperature;
        entity.MaxTokens = request.MaxTokens;
        entity.ThinkingMode = ParseThinkingMode(request.ThinkingMode);
        entity.ReasoningEffort = EmptyToNull(request.ReasoningEffort);
        entity.SupportsTools = request.SupportsTools;
        entity.Enabled = request.Enabled;

        await db.SaveChangesAsync(cancellationToken);
        return Results.Ok(ToView(entity));
    }

    private static async Task<IResult> SetDefaultAsync(
        Guid id,
        HomeAIDbContext db,
        CancellationToken cancellationToken)
    {
        var models = await db.AiModelConfigs.ToListAsync(cancellationToken);
        var target = models.FirstOrDefault(model => model.Id == id)
            ?? throw new NotFoundException($"模型配置不存在：{id}");

        foreach (var model in models)
        {
            model.IsDefault = model.Id == id;
        }

        target.Enabled = true;
        await db.SaveChangesAsync(cancellationToken);
        return Results.Ok(ToView(target));
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        HomeAIDbContext db,
        CancellationToken cancellationToken)
    {
        var entity = await db.AiModelConfigs
            .FirstOrDefaultAsync(model => model.Id == id, cancellationToken)
            ?? throw new NotFoundException($"模型配置不存在：{id}");

        db.AiModelConfigs.Remove(entity);
        await db.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static AiModelView ToView(AiModelConfig model)
        => new(
            model.Id,
            model.Name,
            model.ProviderKey,
            model.BaseUrl,
            model.Model,
            model.ApiKeyEnvVar,
            !string.IsNullOrWhiteSpace(model.ApiKeyEnvVar) || !string.IsNullOrWhiteSpace(model.ApiKeyCiphertext),
            model.Temperature,
            model.MaxTokens,
            model.ThinkingMode.ToString(),
            model.ReasoningEffort,
            model.SupportsTools,
            model.IsDefault,
            model.Enabled);

    private static void Validate(AiModelRequest request)
    {
        var errors = new Dictionary<string, string>();

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            errors["name"] = "名称不能为空";
        }

        if (string.IsNullOrWhiteSpace(request.ProviderKey))
        {
            errors["providerKey"] = "ProviderKey 不能为空";
        }

        if (!Uri.TryCreate(request.BaseUrl, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            errors["baseUrl"] = "BaseUrl 必须是 http/https 绝对地址";
        }

        if (string.IsNullOrWhiteSpace(request.Model))
        {
            errors["model"] = "模型名不能为空";
        }

        if (request.Temperature is < 0 or > 2)
        {
            errors["temperature"] = "Temperature 必须在 0–2";
        }

        if (request.MaxTokens is <= 0)
        {
            errors["maxTokens"] = "MaxTokens 必须大于 0";
        }

        if (errors.Count > 0)
        {
            throw new ValidationException("模型配置参数不合法", errors);
        }
    }

    private static AiThinkingMode ParseThinkingMode(string? value) => value?.ToLowerInvariant() switch
    {
        "enabled" => AiThinkingMode.Enabled,
        "auto" => AiThinkingMode.Auto,
        _ => AiThinkingMode.Disabled
    };

    private static string? EmptyToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
