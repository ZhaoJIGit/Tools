using HomeAI.Domain.Enums;

namespace HomeAI.HomeState.Abstractions;

public interface IHomeStatusProvider
{
    Task<HomeSnapshot> GetAsync(Guid homeId, CancellationToken cancellationToken = default);
}

public interface IEnvironmentService
{
    Task<EnvironmentSnapshot> GetAsync(
        Guid homeId,
        Guid? roomId,
        CancellationToken cancellationToken = default);
}

public sealed record UserPreference(string Key, string ValueJson, string Source);

public interface IUserPreferenceService
{
    Task<IReadOnlyList<UserPreference>> GetAsync(
        Guid homeId,
        Guid? memberId,
        IReadOnlyList<string>? keys,
        CancellationToken cancellationToken = default);

    /// <summary>只返回显式偏好；成员偏好覆盖家庭级偏好。学习型偏好不参与决策。</summary>
    Task<IReadOnlyList<UserPreference>> GetExplicitAsync(
        Guid homeId,
        Guid? memberId,
        IReadOnlyList<string>? keys,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> GetPromptLinesAsync(
        Guid homeId,
        Guid? memberId,
        CancellationToken cancellationToken = default);
}
