using HomeAI.Devices.Abstractions;
using HomeAI.HomeState.Abstractions;
using HomeAI.Shared.Time;
using Microsoft.Extensions.DependencyInjection;

namespace HomeAI.Infrastructure.Persistence.HomeState;

/// <summary>环境视图：室内按房间聚合，室外取名称含「室外/户外」的温湿度传感器。</summary>
public sealed class EnvironmentService : IEnvironmentService
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(2);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IDeviceStateStore _stateStore;
    private readonly IClock _clock;
    private readonly TtlCache<(Guid HomeId, Guid? RoomId), EnvironmentSnapshot> _cache = new();

    public EnvironmentService(
        IServiceScopeFactory scopeFactory,
        IDeviceStateStore stateStore,
        IClock clock)
    {
        _scopeFactory = scopeFactory;
        _stateStore = stateStore;
        _clock = clock;
    }

    public async Task<EnvironmentSnapshot> GetAsync(
        Guid homeId,
        Guid? roomId,
        CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var key = (homeId, roomId);

        if (_cache.TryGet(key, now, out var cached))
        {
            return cached;
        }

        using var scope = _scopeFactory.CreateScope();
        var input = await HomeAggregationLoader.LoadAsync(
            scope.ServiceProvider,
            _stateStore,
            homeId,
            now,
            cancellationToken);

        var snapshot = HomeSnapshotCalculator.CalculateEnvironment(input, roomId);
        _cache.Set(key, snapshot, now, CacheTtl);
        return snapshot;
    }
}
