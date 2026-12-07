using HomeAI.Devices.Abstractions;
using HomeAI.Devices.Models;

namespace HomeAI.Devices.Control;

public sealed class DeviceStateStore : IDeviceStateStore
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, DeviceState> _states = new();

    public event EventHandler<DeviceStateChanged>? Changed;

    public DeviceState? Get(Guid deviceId)
    {
        lock (_gate)
        {
            return _states.GetValueOrDefault(deviceId);
        }
    }

    public void Apply(DeviceState state)
    {
        DeviceState? previous;

        lock (_gate)
        {
            _states.TryGetValue(state.DeviceId, out previous);
            _states[state.DeviceId] = state;
        }

        Changed?.Invoke(this, new DeviceStateChanged(state.DeviceId, state, previous));
    }
}
