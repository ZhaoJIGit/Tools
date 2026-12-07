using System.Text.Json;
using HomeAI.Domain.Entities;
using HomeAI.Domain.Enums;
using HomeAI.HomeState.Abstractions;
using HomeAI.HomeState.Prompting;
using HomeAI.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using PreferenceEntity = HomeAI.Domain.Entities.UserPreference;
using PreferenceView = HomeAI.HomeState.Abstractions.UserPreference;

namespace HomeAI.Infrastructure.Persistence.HomeState;

public sealed class UserPreferenceService : IUserPreferenceService, IPreferenceAdminService
{
    private const int MaxKeyLength = 64;

    private readonly HomeAIDbContext _db;

    public UserPreferenceService(HomeAIDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<PreferenceView>> GetAsync(
        Guid homeId,
        Guid? memberId,
        IReadOnlyList<string>? keys,
        CancellationToken cancellationToken = default)
    {
        var query = _db.UserPreferences
            .AsNoTracking()
            .Where(preference => preference.HomeId == homeId);

        if (memberId is { } id)
        {
            query = query.Where(preference => preference.MemberId == id);
        }

        if (keys is { Count: > 0 })
        {
            query = query.Where(preference => keys.Contains(preference.Key));
        }

        return await query
            .Select(preference => new PreferenceView(
                preference.Key,
                preference.ValueJson,
                preference.Source.ToString()))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PreferenceView>> GetExplicitAsync(
        Guid homeId,
        Guid? memberId,
        IReadOnlyList<string>? keys,
        CancellationToken cancellationToken = default)
    {
        var query = _db.UserPreferences
            .AsNoTracking()
            .Where(preference => preference.HomeId == homeId
                && preference.Source == PreferenceSource.Explicit);

        query = memberId is { } id
            ? query.Where(preference => preference.MemberId == null || preference.MemberId == id)
            : query.Where(preference => preference.MemberId == null);

        if (keys is { Count: > 0 })
        {
            query = query.Where(preference => keys.Contains(preference.Key));
        }

        var rows = await query.ToListAsync(cancellationToken);

        return rows
            .GroupBy(preference => preference.Key, StringComparer.OrdinalIgnoreCase)
            .Select(group => group
                .OrderByDescending(preference => memberId is not null && preference.MemberId == memberId)
                .ThenByDescending(preference => preference.Confidence ?? 0)
                .First())
            .OrderBy(preference => preference.Key, StringComparer.OrdinalIgnoreCase)
            .Select(preference => new PreferenceView(
                preference.Key,
                preference.ValueJson,
                preference.Source.ToString()))
            .ToList();
    }

    public async Task<IReadOnlyList<string>> GetPromptLinesAsync(
        Guid homeId,
        Guid? memberId,
        CancellationToken cancellationToken = default)
    {
        var preferences = await GetExplicitAsync(homeId, memberId, null, cancellationToken);
        return PromptTextFormatter.FormatPreferences(preferences);
    }

    public async Task<IReadOnlyList<PreferenceRecord>> ListAsync(
        Guid homeId,
        Guid? memberId,
        bool explicitOnly,
        CancellationToken cancellationToken = default)
    {
        var query = _db.UserPreferences
            .AsNoTracking()
            .Where(preference => preference.HomeId == homeId);

        if (memberId is { } id)
        {
            query = query.Where(preference => preference.MemberId == id);
        }

        if (explicitOnly)
        {
            query = query.Where(preference => preference.Source == PreferenceSource.Explicit);
        }

        var rows = await query.ToListAsync(cancellationToken);

        return rows
            .OrderBy(preference => preference.Key, StringComparer.OrdinalIgnoreCase)
            .Select(ToRecord)
            .ToList();
    }

    public async Task<PreferenceRecord> UpsertAsync(
        Guid homeId,
        Guid? memberId,
        string key,
        string valueJson,
        PreferenceSource source,
        double? confidence,
        CancellationToken cancellationToken = default)
    {
        var normalizedKey = NormalizeKey(key);
        var normalizedValue = NormalizeValue(valueJson);

        var entity = await _db.UserPreferences.FirstOrDefaultAsync(
            preference => preference.HomeId == homeId
                && preference.MemberId == memberId
                && preference.Key == normalizedKey,
            cancellationToken);

        if (entity is null)
        {
            entity = new PreferenceEntity
            {
                HomeId = homeId,
                MemberId = memberId,
                Key = normalizedKey
            };
            _db.UserPreferences.Add(entity);
        }

        entity.ValueJson = normalizedValue;
        entity.Source = source;
        entity.Confidence = confidence is null ? null : Math.Clamp(confidence.Value, 0, 1);

        await _db.SaveChangesAsync(cancellationToken);
        return ToRecord(entity);
    }

    public async Task<bool> DeleteAsync(
        Guid homeId,
        Guid? memberId,
        string key,
        CancellationToken cancellationToken = default)
    {
        var entity = await _db.UserPreferences.FirstOrDefaultAsync(
            preference => preference.HomeId == homeId
                && preference.MemberId == memberId
                && preference.Key == key,
            cancellationToken);

        if (entity is null)
        {
            return false;
        }

        _db.UserPreferences.Remove(entity);
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static PreferenceRecord ToRecord(PreferenceEntity preference)
        => new(
            preference.Id,
            preference.MemberId,
            preference.Key,
            preference.ValueJson,
            preference.Source.ToString(),
            preference.Confidence);

    private static string NormalizeKey(string key)
    {
        var normalized = key?.Trim() ?? string.Empty;

        if (normalized.Length == 0)
        {
            throw new ArgumentException("偏好键不能为空", nameof(key));
        }

        if (normalized.Length > MaxKeyLength)
        {
            throw new ArgumentException($"偏好键不能超过 {MaxKeyLength} 个字符", nameof(key));
        }

        return normalized;
    }

    private static string NormalizeValue(string valueJson)
    {
        if (string.IsNullOrWhiteSpace(valueJson))
        {
            return "null";
        }

        try
        {
            using var document = JsonDocument.Parse(valueJson);
            return document.RootElement.GetRawText();
        }
        catch (JsonException exception)
        {
            throw new ArgumentException("偏好值必须是合法 JSON", nameof(valueJson), exception);
        }
    }
}
