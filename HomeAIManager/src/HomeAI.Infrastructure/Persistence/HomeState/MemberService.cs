using HomeAI.Domain.Entities;
using HomeAI.HomeState.Abstractions;
using HomeAI.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HomeAI.Infrastructure.Persistence.HomeState;

public sealed class MemberService : IMemberService
{
    private const int MaxDisplayNameLength = 64;

    private readonly HomeAIDbContext _db;

    public MemberService(HomeAIDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<MemberSummary>> ListAsync(
        Guid homeId,
        bool includeInactive,
        CancellationToken cancellationToken = default)
    {
        var query = _db.Members
            .AsNoTracking()
            .Where(member => member.HomeId == homeId);

        if (!includeInactive)
        {
            query = query.Where(member => member.IsActive);
        }

        var members = await query.ToListAsync(cancellationToken);

        return members
            .OrderBy(member => member.DisplayName, StringComparer.OrdinalIgnoreCase)
            .Select(ToSummary)
            .ToList();
    }

    public async Task<MemberSummary> CreateAsync(
        Guid homeId,
        MemberInput input,
        CancellationToken cancellationToken = default)
    {
        var displayName = NormalizeName(input.DisplayName);

        var duplicate = await _db.Members.AnyAsync(
            member => member.HomeId == homeId
                && member.IsActive
                && member.DisplayName == displayName,
            cancellationToken);

        if (duplicate)
        {
            throw new InvalidOperationException($"成员名称已存在：{displayName}");
        }

        var entity = new Member
        {
            HomeId = homeId,
            DisplayName = displayName,
            Role = input.Role,
            IsActive = input.IsActive
        };

        _db.Members.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);
        return ToSummary(entity);
    }

    public async Task<MemberSummary?> UpdateAsync(
        Guid homeId,
        Guid memberId,
        MemberInput input,
        CancellationToken cancellationToken = default)
    {
        var entity = await _db.Members.FirstOrDefaultAsync(
            member => member.HomeId == homeId && member.Id == memberId,
            cancellationToken);

        if (entity is null)
        {
            return null;
        }

        entity.DisplayName = NormalizeName(input.DisplayName);
        entity.Role = input.Role;
        entity.IsActive = input.IsActive;

        await _db.SaveChangesAsync(cancellationToken);
        return ToSummary(entity);
    }

    public async Task<bool> DeactivateAsync(
        Guid homeId,
        Guid memberId,
        CancellationToken cancellationToken = default)
    {
        var entity = await _db.Members.FirstOrDefaultAsync(
            member => member.HomeId == homeId && member.Id == memberId,
            cancellationToken);

        if (entity is null)
        {
            return false;
        }

        entity.IsActive = false;
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static MemberSummary ToSummary(Member member)
        => new(member.Id, member.DisplayName, member.Role.ToString(), member.IsActive);

    private static string NormalizeName(string displayName)
    {
        var normalized = displayName?.Trim() ?? string.Empty;

        if (normalized.Length == 0)
        {
            throw new ArgumentException("成员名称不能为空", nameof(displayName));
        }

        if (normalized.Length > MaxDisplayNameLength)
        {
            throw new ArgumentException($"成员名称不能超过 {MaxDisplayNameLength} 个字符", nameof(displayName));
        }

        return normalized;
    }
}
