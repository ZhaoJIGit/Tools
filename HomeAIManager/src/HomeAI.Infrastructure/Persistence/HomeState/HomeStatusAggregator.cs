using HomeAI.Devices.Abstractions;
using HomeAI.HomeState.Abstractions;
using HomeAI.Shared.Time;
using Microsoft.Extensions.DependencyInjection;

namespace HomeAI.Infrastructure.Persistence.HomeState;

/// <summary>
/// 家庭快照聚合：设备元数据来自目录，状态只读 IDeviceStateStore；结果缓存 2 秒。
/// </summary>
public sealed class HomeStatusAggregator : IHomeStatusProvider
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(2);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IDeviceStateStore _stateStore;
    private readonly IClock _clock;
    private readonly TtlCache<Guid, HomeSnapshot> _cache = new();

    public HomeStatusAggregator(
        IServiceScopeFactory scopeFactory,
        IDeviceStateStore stateStore,
        IClock clock)
    {
        _scopeFactory = scopeFactory;
        _stateStore = stateStore;
        _clock = clock;
    }

    public async Task<HomeSnapshot> GetAsync(Guid homeId, CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;

        if (_cache.TryGet(homeId, now, out var cached))
        {
            return cached with { FromCache = true };
        }

        using var scope = _scopeFactory.CreateScope();
        var input = await HomeAggregationLoader.LoadAsync(
            scope.ServiceProvider,
            _stateStore,
            homeId,
            now,
            cancellationToken);

        var snapshot = HomeSnapshotCalculator.Calculate(input);
        _cache.Set(homeId, snapshot, now, CacheTtl);
        return snapshot;
    }
}
