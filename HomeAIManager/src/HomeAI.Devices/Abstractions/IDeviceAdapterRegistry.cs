using HomeAI.Devices.Models;

namespace HomeAI.Devices.Abstractions;

public interface IDeviceAdapterRegistry
{
    IReadOnlyList<IDeviceAdapter> Adapters { get; }

    IDeviceAdapter? Find(string adapterKey);
}

public sealed class DeviceAdapterRegistry : IDeviceAdapterRegistry
{
    private readonly Dictionary<string, IDeviceAdapter> _adapters;

    public DeviceAdapterRegistry(IEnumerable<IDeviceAdapter> adapters)
    {
        _adapters = new Dictionary<string, IDeviceAdapter>(StringComparer.OrdinalIgnoreCase);
        foreach (var adapter in adapters)
        {
            if (!_adapters.TryAdd(adapter.AdapterKey, adapter))
            {
                throw new InvalidOperationException($"重复注册的设备适配器：{adapter.AdapterKey}");
            }
        }
    }

    public IReadOnlyList<IDeviceAdapter> Adapters => _adapters.Values.ToList();

    public IDeviceAdapter? Find(string adapterKey)
        => _adapters.GetValueOrDefault(adapterKey);
}
