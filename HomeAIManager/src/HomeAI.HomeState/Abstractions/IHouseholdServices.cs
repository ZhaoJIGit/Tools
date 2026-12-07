using HomeAI.Domain.Enums;

namespace HomeAI.HomeState.Abstractions;

public sealed record MemberSummary(
    Guid Id,
    string DisplayName,
    string Role,
    bool IsActive);

public sealed record MemberInput(
    string DisplayName,
    MemberRole Role,
    bool IsActive = true);

public interface IMemberService
{
    Task<IReadOnlyList<MemberSummary>> ListAsync(
        Guid homeId,
        bool includeInactive,
        CancellationToken cancellationToken = default);

    Task<MemberSummary> CreateAsync(
        Guid homeId,
        MemberInput input,
        CancellationToken cancellationToken = default);

    Task<MemberSummary?> UpdateAsync(
        Guid homeId,
        Guid memberId,
        MemberInput input,
        CancellationToken cancellationToken = default);

    Task<bool> DeactivateAsync(
        Guid homeId,
        Guid memberId,
        CancellationToken cancellationToken = default);
}

public sealed record PreferenceRecord(
    Guid Id,
    Guid? MemberId,
    string Key,
    string ValueJson,
    string Source,
    double? Confidence);

public interface IPreferenceAdminService
{
    Task<IReadOnlyList<PreferenceRecord>> ListAsync(
        Guid homeId,
        Guid? memberId,
        bool explicitOnly,
        CancellationToken cancellationToken = default);

    Task<PreferenceRecord> UpsertAsync(
        Guid homeId,
        Guid? memberId,
        string key,
        string valueJson,
        PreferenceSource source,
        double? confidence,
        CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(
        Guid homeId,
        Guid? memberId,
        string key,
        CancellationToken cancellationToken = default);
}

public sealed record MemoryRecord(
    Guid Id,
    Guid? MemberId,
    string Fact,
    IReadOnlyList<string> Tags,
    double Confidence,
    Guid? SourceConversationId,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastUsedAt);

public sealed record MemoryInput(
    Guid? MemberId,
    string Fact,
    IReadOnlyList<string>? Tags,
    double Confidence = 1.0,
    Guid? SourceConversationId = null);

public interface IMemoryService
{
    Task<IReadOnlyList<MemoryRecord>> ListAsync(
        Guid homeId,
        Guid? memberId,
        string? query,
        int limit,
        CancellationToken cancellationToken = default);

    Task<MemoryRecord> CreateAsync(
        Guid homeId,
        MemoryInput input,
        CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(
        Guid homeId,
        Guid memoryId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> GetPromptLinesAsync(
        Guid homeId,
        Guid? memberId,
        int limit,
        CancellationToken cancellationToken = default);
}
