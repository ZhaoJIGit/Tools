using System.Runtime.CompilerServices;
using HomeAI.Devices.Abstractions;
using HomeAI.Devices.Models;

namespace HomeAI.TestSupport.Devices;

public sealed class FakeDeviceAdapter : IDeviceAdapter
{
    public string AdapterKey { get; init; } = "fake";

    public List<AdapterCommand> Commands { get; } = [];

    public List<DeviceDescriptor> Devices { get; } = [];

    public AdapterHealth Health { get; set; } = AdapterHealth.Healthy("fake");

    public Func<AdapterCommand, AdapterCommandResult> ExecuteHandler { get; set; }
        = _ => AdapterCommandResult.Ok();

    public Func<AdapterCommand, CancellationToken, Task<AdapterCommandResult>>? ExecuteAsyncHandler { get; set; }

    public Func<string, AdapterStateSnapshot>? StateProvider { get; set; }

    public Task<AdapterHealth> CheckHealthAsync(CancellationToken cancellationToken)
        => Task.FromResult(Health);

    public Task<IReadOnlyList<DeviceDescriptor>> DiscoverAsync(CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<DeviceDescriptor>>(Devices);

    public Task<AdapterStateSnapshot> GetStateAsync(string externalId, CancellationToken cancellationToken)
    {
        if (StateProvider is null)
        {
            throw new InvalidOperationException("未配置 StateProvider");
        }

        return Task.FromResult(StateProvider(externalId));
    }

    public async Task<AdapterCommandResult> ExecuteAsync(
        AdapterCommand command,
        CancellationToken cancellationToken)
    {
        Commands.Add(command);
        return ExecuteAsyncHandler is null
            ? ExecuteHandler(command)
            : await ExecuteAsyncHandler(command, cancellationToken);
    }

    public async IAsyncEnumerable<AdapterEvent> WatchAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.CompletedTask;
        yield break;
    }
}

public sealed class InMemoryDeviceCatalog : IDeviceCatalog
{
    private readonly Dictionary<Guid, DeviceDescriptor> _devices = new();

    public void Add(DeviceDescriptor device) => _devices[device.Id] = device;

    public Task<DeviceDescriptor?> FindAsync(
        Guid deviceId,
        CancellationToken cancellationToken = default)
        => Task.FromResult(_devices.GetValueOrDefault(deviceId));

    public Task<IReadOnlyList<DeviceDescriptor>> ListAsync(
        Guid homeId,
        CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<DeviceDescriptor>>(
            _devices.Values.Where(device => device.HomeId == homeId).ToList());
}

public sealed class InMemoryDeviceCommandAuditStore : IDeviceCommandAuditStore
{
    public List<DeviceCommandAuditRecord> Records { get; } = [];

    public Task RecordAsync(
        DeviceCommandAuditRecord record,
        CancellationToken cancellationToken = default)
    {
        Records.Add(record);
        return Task.CompletedTask;
    }
}
