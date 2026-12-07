using System.Text.Json;
using HomeAI.Domain.Entities;
using HomeAI.HomeState.Abstractions;
using HomeAI.HomeState.Prompting;
using HomeAI.Infrastructure.Persistence;
using HomeAI.Shared.Time;
using Microsoft.EntityFrameworkCore;

namespace HomeAI.Infrastructure.Persistence.HomeState;

public sealed class MemoryService : IMemoryService
{
    private const int MaxFactLength = 500;
    private const int MaxTags = 10;
    private const int MaxTagLength = 32;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HomeAIDbContext _db;
    private readonly IClock _clock;

    public MemoryService(HomeAIDbContext db, IClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<IReadOnlyList<MemoryRecord>> ListAsync(
        Guid homeId,
        Guid? memberId,
        string? query,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var dbQuery = _db.MemoryFacts
            .AsNoTracking()
            .Where(memory => memory.HomeId == homeId);

        if (memberId is { } id)
        {
            dbQuery = dbQuery.Where(memory => memory.MemberId == null || memory.MemberId == id);
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim();
            dbQuery = dbQuery.Where(memory => memory.Fact.Contains(term));
        }

        var facts = await dbQuery.ToListAsync(cancellationToken);

        return facts
            .OrderByDescending(memory => memory.Confidence)
            .ThenByDescending(memory => memory.LastUsedAt)
            .Take(Math.Clamp(limit, 1, 50))
            .Select(ToRecord)
            .ToList();
    }

    public async Task<MemoryRecord> CreateAsync(
        Guid homeId,
        MemoryInput input,
        CancellationToken cancellationToken = default)
    {
        var fact = NormalizeFact(input.Fact);
        var tags = NormalizeTags(input.Tags);
        var now = _clock.UtcNow;

        var entity = new MemoryFact
        {
            HomeId = homeId,
            MemberId = input.MemberId,
            Fact = fact,
            TagsJson = tags.Count == 0 ? null : JsonSerializer.Serialize(tags, JsonOptions),
            Confidence = Math.Clamp(input.Confidence, 0, 1),
            SourceConversationId = input.SourceConversationId,
            CreatedAt = now,
            LastUsedAt = now
        };

        _db.MemoryFacts.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);
        return ToRecord(entity);
    }

    public async Task<bool> DeleteAsync(
        Guid homeId,
        Guid memoryId,
        CancellationToken cancellationToken = default)
    {
        var entity = await _db.MemoryFacts.FirstOrDefaultAsync(
            memory => memory.HomeId == homeId && memory.Id == memoryId,
            cancellationToken);

        if (entity is null)
        {
            return false;
        }

        _db.MemoryFacts.Remove(entity);
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<string>> GetPromptLinesAsync(
        Guid homeId,
        Guid? memberId,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var memories = await ListAsync(homeId, memberId, null, limit, cancellationToken);
        return PromptTextFormatter.FormatMemories(memories);
    }

    private static MemoryRecord ToRecord(MemoryFact memory)
        => new(
            memory.Id,
            memory.MemberId,
            memory.Fact,
            DeserializeTags(memory.TagsJson),
            memory.Confidence,
            memory.SourceConversationId,
            memory.CreatedAt,
            memory.LastUsedAt);

    private static IReadOnlyList<string> DeserializeTags(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<string>>(json, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string NormalizeFact(string fact)
    {
        var normalized = fact?.Trim() ?? string.Empty;

        if (normalized.Length == 0)
        {
            throw new ArgumentException("记忆内容不能为空", nameof(fact));
        }

        if (normalized.Length > MaxFactLength)
        {
            throw new ArgumentException($"记忆内容不能超过 {MaxFactLength} 个字符", nameof(fact));
        }

        return normalized;
    }

    private static IReadOnlyList<string> NormalizeTags(IReadOnlyList<string>? tags)
    {
        if (tags is null || tags.Count == 0)
        {
            return [];
        }

        return tags
            .Select(tag => tag?.Trim() ?? string.Empty)
            .Where(tag => tag.Length > 0 && tag.Length <= MaxTagLength)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxTags)
            .ToList();
    }
}
