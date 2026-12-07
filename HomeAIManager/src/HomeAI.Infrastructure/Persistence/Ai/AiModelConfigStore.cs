using HomeAI.Ai.Abstractions;
using HomeAI.Ai.Models;
using HomeAI.Domain.Entities;
using HomeAI.Domain.Enums;
using HomeAI.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HomeAI.Infrastructure.Persistence.Ai;

public sealed class AiModelConfigStore : IAiModelConfigStore
{
    private readonly HomeAIDbContext _db;

    public AiModelConfigStore(HomeAIDbContext db)
    {
        _db = db;
    }

    public async Task<AiModelConfigSnapshot?> GetAsync(
        Guid? modelConfigId,
        CancellationToken cancellationToken = default)
    {
        AiModelConfig? entity;

        if (modelConfigId is { } configId)
        {
            entity = await _db.AiModelConfigs
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == configId, cancellationToken);
        }
        else
        {
            entity = await _db.AiModelConfigs
                .AsNoTracking()
                .Where(x => x.Enabled)
                .OrderByDescending(x => x.IsDefault)
                .ThenBy(x => x.Name)
                .FirstOrDefaultAsync(cancellationToken);
        }

        return entity is null ? null : Map(entity);
    }

    private static AiModelConfigSnapshot Map(AiModelConfig entity)
    {
        return new AiModelConfigSnapshot(
            entity.Id,
            entity.Name,
            entity.ProviderKey,
            entity.BaseUrl,
            entity.Model,
            entity.ApiKeyEnvVar,
            entity.ApiKeyCiphertext,
            entity.Temperature,
            entity.MaxTokens,
            MapThinkingMode(entity.ThinkingMode),
            ParseReasoningEffort(entity.ReasoningEffort),
            entity.SupportsTools,
            entity.Enabled);
    }

    private static ThinkingMode MapThinkingMode(AiThinkingMode mode) => mode switch
    {
        AiThinkingMode.Enabled => ThinkingMode.Enabled,
        AiThinkingMode.Auto => ThinkingMode.Auto,
        _ => ThinkingMode.Disabled
    };

    private static ReasoningEffort? ParseReasoningEffort(string? effort) => effort?.ToLowerInvariant() switch
    {
        "low" => ReasoningEffort.Low,
        "high" => ReasoningEffort.High,
        "max" => ReasoningEffort.Max,
        _ => null
    };
}
