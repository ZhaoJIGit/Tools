using HomeAI.Devices.Abstractions;
using HomeAI.Devices.Models;
using HomeAI.Infrastructure.Persistence;
using HomeAI.Shared.Events;
using Microsoft.EntityFrameworkCore;

namespace HomeAI.Api.Realtime;

/// <summary>
/// 订阅所有设备适配器的状态流，写入 DeviceStateStore 并推送到 WebSocket。
/// </summary>
public sealed class DeviceStateSyncService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IDeviceAdapterRegistry _adapters;
    private readonly IDeviceStateStore _stateStore;
    private readonly IRealtimeNotifier _notifier;
    private readonly ILogger<DeviceStateSyncService> _logger;

    public DeviceStateSyncService(
        IServiceScopeFactory scopeFactory,
        IDeviceAdapterRegistry adapters,
        IDeviceStateStore stateStore,
        IRealtimeNotifier notifier,
        ILogger<DeviceStateSyncService> logger)
    {
        _scopeFactory = scopeFactory;
        _adapters = adapters;
        _stateStore = stateStore;
        _notifier = notifier;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var mapping = await BuildMappingAsync(stoppingToken);

                if (mapping.Count == 0)
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                    continue;
                }

                var tasks = _adapters.Adapters
                    .Select(adapter => WatchAdapterAsync(adapter, mapping, stoppingToken))
                    .ToList();

                await Task.WhenAll(tasks);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "设备状态同步异常，5 秒后重试");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task<Dictionary<string, Guid>> BuildMappingAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HomeAIDbContext>();
        var homeId = await db.Homes.Select(home => home.Id).FirstOrDefaultAsync(cancellationToken);

        if (homeId == Guid.Empty)
        {
            return [];
        }

        var catalog = scope.ServiceProvider.GetRequiredService<IDeviceCatalog>();
        var devices = await catalog.ListAsync(homeId, cancellationToken);

        return devices.ToDictionary(
            device => $"{device.AdapterKey}|{device.ExternalId}",
            device => device.Id,
            StringComparer.Ordinal);
    }

    private async Task WatchAdapterAsync(
        IDeviceAdapter adapter,
        IReadOnlyDictionary<string, Guid> mapping,
        CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await foreach (var adapterEvent in adapter.WatchAsync(cancellationToken))
                {
                    var key = $"{adapter.AdapterKey}|{adapterEvent.ExternalId}";

                    if (!mapping.TryGetValue(key, out var deviceId))
                    {
                        continue;
                    }

                    var snapshot = adapterEvent.Snapshot;
                    var state = new DeviceState(
                        deviceId,
                        snapshot.Online,
                        snapshot.Values,
                        snapshot.LastUpdated,
                        adapter.AdapterKey);

                    _stateStore.Apply(state);
                    await _notifier.PublishAsync(
                        "device.state",
                        new
                        {
                            deviceId,
                            online = state.Online,
                            values = state.Values,
                            updatedAt = state.LastUpdated
                        },
                        cancellationToken);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "适配器状态流中断 {AdapterKey}", adapter.AdapterKey);
            }

            await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);
        }
    }
}
