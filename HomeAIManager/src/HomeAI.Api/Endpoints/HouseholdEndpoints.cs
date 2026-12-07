using System.Text.Json;
using HomeAI.Domain.Enums;
using HomeAI.HomeState.Abstractions;
using HomeAI.Shared.Exceptions;

namespace HomeAI.Api.Endpoints;

public sealed record MemberRequest(
    string DisplayName,
    string Role,
    bool IsActive = true);

public sealed record PreferenceUpsertRequest(
    Guid? MemberId,
    string Key,
    JsonElement Value,
    string Source = "Explicit",
    double? Confidence = null);

public sealed record MemoryCreateRequest(
    Guid? MemberId,
    string Fact,
    List<string>? Tags,
    double Confidence = 1.0,
    Guid? SourceConversationId = null);

public static class HouseholdEndpoints
{
    public static IEndpointRouteBuilder MapHouseholdEndpoints(this IEndpointRouteBuilder app)
    {
        var members = app.MapGroup("/api/members");
        members.MapGet("/", ListMembersAsync);
        members.MapPost("/", CreateMemberAsync);
        members.MapPut("/{memberId:guid}", UpdateMemberAsync);
        members.MapDelete("/{memberId:guid}", DeactivateMemberAsync);

        var preferences = app.MapGroup("/api/preferences");
        preferences.MapGet("/", ListPreferencesAsync);
        preferences.MapPut("/", UpsertPreferenceAsync);
        preferences.MapDelete("/", DeletePreferenceAsync);

        var memory = app.MapGroup("/api/memory");
        memory.MapGet("/", ListMemoryAsync);
        memory.MapPost("/", CreateMemoryAsync);
        memory.MapDelete("/{memoryId:guid}", DeleteMemoryAsync);

        return app;
    }

    private static async Task<IResult> ListMembersAsync(
        Guid homeId,
        bool? includeInactive,
        IMemberService members,
        CancellationToken cancellationToken)
        => Results.Ok(await members.ListAsync(homeId, includeInactive ?? false, cancellationToken));

    private static async Task<IResult> CreateMemberAsync(
        Guid homeId,
        MemberRequest request,
        IMemberService members,
        CancellationToken cancellationToken)
    {
        var input = ToMemberInput(request);

        try
        {
            var created = await members.CreateAsync(homeId, input, cancellationToken);
            return Results.Created($"/api/members/{created.Id}", created);
        }
        catch (InvalidOperationException exception)
        {
            throw new ConflictException(exception.Message);
        }
        catch (ArgumentException exception)
        {
            throw new ValidationException(exception.Message);
        }
    }

    private static async Task<IResult> UpdateMemberAsync(
        Guid memberId,
        Guid homeId,
        MemberRequest request,
        IMemberService members,
        CancellationToken cancellationToken)
    {
        var input = ToMemberInput(request);

        try
        {
            var updated = await members.UpdateAsync(homeId, memberId, input, cancellationToken);
            return updated is null
                ? throw new NotFoundException($"成员不存在：{memberId}")
                : Results.Ok(updated);
        }
        catch (ArgumentException exception)
        {
            throw new ValidationException(exception.Message);
        }
    }

    private static async Task<IResult> DeactivateMemberAsync(
        Guid memberId,
        Guid homeId,
        IMemberService members,
        CancellationToken cancellationToken)
    {
        var deactivated = await members.DeactivateAsync(homeId, memberId, cancellationToken);
        return deactivated
            ? Results.NoContent()
            : throw new NotFoundException($"成员不存在：{memberId}");
    }

    private static async Task<IResult> ListPreferencesAsync(
        Guid homeId,
        Guid? memberId,
        bool? explicitOnly,
        IPreferenceAdminService preferences,
        CancellationToken cancellationToken)
        => Results.Ok(await preferences.ListAsync(homeId, memberId, explicitOnly ?? false, cancellationToken));

    private static async Task<IResult> UpsertPreferenceAsync(
        Guid homeId,
        PreferenceUpsertRequest request,
        IPreferenceAdminService preferences,
        CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<PreferenceSource>(request.Source, ignoreCase: true, out var source))
        {
            throw new ValidationException(
                "偏好来源不合法",
                new Dictionary<string, string> { ["source"] = "仅支持 Explicit 或 Inferred" });
        }

        if (request.Value.ValueKind == JsonValueKind.Undefined)
        {
            throw new ValidationException(
                "偏好值不能为空",
                new Dictionary<string, string> { ["value"] = "必须是合法 JSON" });
        }

        try
        {
            var saved = await preferences.UpsertAsync(
                homeId,
                request.MemberId,
                request.Key,
                request.Value.GetRawText(),
                source,
                request.Confidence,
                cancellationToken);

            return Results.Ok(saved);
        }
        catch (ArgumentException exception)
        {
            throw new ValidationException(exception.Message);
        }
    }

    private static async Task<IResult> DeletePreferenceAsync(
        Guid homeId,
        Guid? memberId,
        string key,
        IPreferenceAdminService preferences,
        CancellationToken cancellationToken)
    {
        var deleted = await preferences.DeleteAsync(homeId, memberId, key, cancellationToken);
        return deleted
            ? Results.NoContent()
            : throw new NotFoundException($"偏好不存在：{key}");
    }

    private static async Task<IResult> ListMemoryAsync(
        Guid homeId,
        Guid? memberId,
        string? query,
        int? limit,
        IMemoryService memory,
        CancellationToken cancellationToken)
        => Results.Ok(await memory.ListAsync(homeId, memberId, query, limit ?? 20, cancellationToken));

    private static async Task<IResult> CreateMemoryAsync(
        Guid homeId,
        MemoryCreateRequest request,
        IMemoryService memory,
        CancellationToken cancellationToken)
    {
        try
        {
            var created = await memory.CreateAsync(
                homeId,
                new MemoryInput(
                    request.MemberId,
                    request.Fact,
                    request.Tags,
                    request.Confidence,
                    request.SourceConversationId),
                cancellationToken);

            return Results.Created($"/api/memory/{created.Id}", created);
        }
        catch (ArgumentException exception)
        {
            throw new ValidationException(exception.Message);
        }
    }

    private static async Task<IResult> DeleteMemoryAsync(
        Guid memoryId,
        Guid homeId,
        IMemoryService memory,
        CancellationToken cancellationToken)
    {
        var deleted = await memory.DeleteAsync(homeId, memoryId, cancellationToken);
        return deleted
            ? Results.NoContent()
            : throw new NotFoundException($"记忆不存在：{memoryId}");
    }

    private static MemberInput ToMemberInput(MemberRequest request)
    {
        if (!Enum.TryParse<MemberRole>(request.Role, ignoreCase: true, out var role))
        {
            throw new ValidationException(
                "成员角色不合法",
                new Dictionary<string, string> { ["role"] = "仅支持 Owner、Member、Guest" });
        }

        return new MemberInput(request.DisplayName, role, request.IsActive);
    }
}
