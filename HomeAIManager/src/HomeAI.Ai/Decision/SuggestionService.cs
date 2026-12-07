using System.Collections.Concurrent;
using HomeAI.Devices.Abstractions;
using HomeAI.HomeState.Abstractions;
using HomeAI.Shared.Time;
using Microsoft.Extensions.DependencyInjection;

namespace HomeAI.Ai.Decision;

public sealed class SuggestionService
{
    private static readonly TimeSpan DismissTtl = TimeSpan.FromMinutes(10);

    private readonly ConcurrentDictionary<string, DateTimeOffset> _dismissed = new();
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHomeStatusProvider _homeStatus;
    private readonly IClock _clock;

    public SuggestionService(
        IServiceScopeFactory scopeFactory,
        IHomeStatusProvider homeStatus,
        IClock clock)
    {
        _scopeFactory = scopeFactory;
        _homeStatus = homeStatus;
        _clock = clock;
    }

    public async Task<IReadOnlyList<Suggestion>> GetAsync(
        Guid homeId,
        CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var snapshot = await _homeStatus.GetAsync(homeId, cancellationToken);

        using var scope = _scopeFactory.CreateScope();
        var query = scope.ServiceProvider.GetRequiredService<IDeviceQueryService>();
        var devices = await query.ListAsync(homeId, null, null, false, 200, cancellationToken);

        return SuggestionEngine.Evaluate(snapshot, devices)
            .Where(suggestion => !IsDismissed(homeId, suggestion.Id, now))
            .ToList();
    }

    public void Dismiss(Guid homeId, string suggestionId)
    {
        var now = _clock.UtcNow;
        _dismissed[Key(homeId, suggestionId)] = now + DismissTtl;

        foreach (var key in _dismissed.Where(item => item.Value <= now).Select(item => item.Key).ToList())
        {
            _dismissed.TryRemove(key, out _);
        }
    }

    private bool IsDismissed(Guid homeId, string suggestionId, DateTimeOffset now)
        => _dismissed.TryGetValue(Key(homeId, suggestionId), out var until) && until > now;

    private static string Key(Guid homeId, string suggestionId) => $"{homeId:N}:{suggestionId}";
}
