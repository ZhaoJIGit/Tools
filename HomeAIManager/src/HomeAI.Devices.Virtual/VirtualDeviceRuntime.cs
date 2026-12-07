using System.Collections.Concurrent;
using System.Threading.Channels;
using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;
using HomeAI.Shared.Time;

namespace HomeAI.Devices.Virtual;

public enum VirtualFaultKind
{
    Offline,
    Timeout,
    Reject,
    Slow,
    Drift
}

public sealed record VirtualFault(
    string ExternalId,
    VirtualFaultKind Kind,
    DateTimeOffset? ExpiresAt,
    double Probability = 1.0);

public sealed class VirtualDevice
{
    public VirtualDevice(
        string externalId,
        string name,
        DeviceType deviceType,
        IReadOnlyList<DeviceCapability> capabilities,
        IReadOnlyDictionary<string, string>? attributes = null)
    {
        ExternalId = externalId;
        Name = name;
        DeviceType = deviceType;
        Capabilities = capabilities;
        Attributes = attributes ?? new Dictionary<string, string>();
    }

    public string ExternalId { get; }

    public string Name { get; }

    public string? RoomName { get; set; }

    public DeviceType DeviceType { get; }

    public IReadOnlyList<DeviceCapability> Capabilities { get; }

    public IReadOnlyDictionary<string, string> Attributes { get; }

    public bool Online { get; set; } = true;

    public Dictionary<Capability, object?> Values { get; } = new();

    public AdapterStateSnapshot ToSnapshot(DateTimeOffset now)
        => new(
            ExternalId,
            Online,
            new Dictionary<Capability, object?>(Values),
            now,
            "virtual");

    public DeviceDescriptor ToDescriptor(string adapterKey = "virtual")
    {
        var attributes = new Dictionary<string, string>(Attributes);

        if (!string.IsNullOrWhiteSpace(RoomName))
        {
            attributes["room"] = RoomName;
        }

        return new DeviceDescriptor(
            ExternalId,
            Name,
            DeviceType,
            Brand: "Virtual",
            Capabilities,
            attributes,
            AdapterKey: adapterKey);
    }
}

/// <summary>
/// 虚拟设备运行时：设备集合、状态、故障与事件通道。无外部依赖。
/// </summary>
public sealed class VirtualDeviceRuntime
{
    private readonly IClock _clock;
    private readonly ConcurrentDictionary<string, VirtualDevice> _devices = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, VirtualFault> _faults = new(StringComparer.Ordinal);
    private readonly Channel<AdapterEvent> _events = Channel.CreateUnbounded<AdapterEvent>();

    public VirtualDeviceRuntime(IClock clock)
    {
        _clock = clock;
    }

    public ChannelReader<AdapterEvent> Events => _events.Reader;

    public bool IsSeeded { get; private set; }

    public void Seed(IEnumerable<VirtualDevice> devices)
    {
        if (IsSeeded)
        {
            return;
        }

        foreach (var device in devices)
        {
            _devices[device.ExternalId] = device;
        }

        IsSeeded = true;
    }

    public IReadOnlyList<VirtualDevice> Devices => _devices.Values.ToList();

    public bool TryGet(string externalId, out VirtualDevice device)
        => _devices.TryGetValue(externalId, out device!);

    public void Publish(VirtualDevice device)
        => _events.Writer.TryWrite(new AdapterEvent(device.ExternalId, device.ToSnapshot(_clock.UtcNow)));

    public void SetFault(string externalId, VirtualFaultKind kind, TimeSpan? duration = null, double probability = 1.0)
    {
        _faults[externalId] = new VirtualFault(
            externalId,
            kind,
            duration is null ? null : _clock.UtcNow.Add(duration.Value),
            probability);
    }

    public void ClearFault(string externalId) => _faults.TryRemove(externalId, out _);

    public VirtualFault? GetActiveFault(string externalId)
    {
        if (!_faults.TryGetValue(externalId, out var fault))
        {
            return null;
        }

        if (fault.ExpiresAt is { } expiresAt && expiresAt <= _clock.UtcNow)
        {
            _faults.TryRemove(externalId, out _);
            return null;
        }

        if (fault.Probability < 1.0 && Random.Shared.NextDouble() > fault.Probability)
        {
            return null;
        }

        return fault;
    }
}
