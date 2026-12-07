using HomeAI.Devices.Abstractions;
using HomeAI.Devices.Models;
using HomeAI.Devices.Virtual;
using HomeAI.Devices.Virtual.Configuration;
using HomeAI.Domain.Enums;
using HomeAI.Shared.Results;
using HomeAI.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace HomeAI.UnitTests.Devices;

public sealed class VirtualDeviceAdapterTests
{
    [Fact]
    public async Task Discover_returns_expected_sample_home()
    {
        var ct = TestContext.Current.CancellationToken;
        var harness = new Harness();

        var devices = await harness.Adapter.DiscoverAsync(ct);
        var again = await harness.Adapter.DiscoverAsync(ct);

        Assert.Equal(53, devices.Count);
        Assert.Equal(devices.Count, again.Count);
        Assert.Equal(10, devices.Count(device => device.DeviceType == DeviceType.Light));
        Assert.Equal(15, devices.Count(device => device.DeviceType == DeviceType.Outlet));
        Assert.Equal(3, devices.Count(device => device.DeviceType == DeviceType.Climate));
        Assert.Equal(3, devices.Count(device => device.DeviceType == DeviceType.Cover));
        Assert.Equal(3, devices.Count(device => device.DeviceType == DeviceType.Radar));
        Assert.Equal(2, devices.Count(device => device.DeviceType == DeviceType.BathHeater));
        Assert.Equal(13, devices.Count(device => device.DeviceType == DeviceType.Sensor));
    }

    [Fact]
    public async Task Execute_power_updates_state_and_emits_event()
    {
        var ct = TestContext.Current.CancellationToken;
        var harness = new Harness();
        await harness.Adapter.DiscoverAsync(ct);

        var result = await harness.Adapter.ExecuteAsync(
            Command("virtual.light.01", Capability.Power, "on"),
            ct);

        Assert.True(result.Success);
        var state = await harness.Adapter.GetStateAsync("virtual.light.01", ct);
        Assert.Equal("on", state.Values[Capability.Power]);
        Assert.True(harness.Runtime.Events.TryRead(out var adapterEvent));
        Assert.Equal("virtual.light.01", adapterEvent!.ExternalId);
    }

    [Fact]
    public async Task Brightness_is_clamped_by_virtual_adapter()
    {
        var ct = TestContext.Current.CancellationToken;
        var harness = new Harness();
        await harness.Adapter.DiscoverAsync(ct);

        var result = await harness.Adapter.ExecuteAsync(
            Command("virtual.light.01", Capability.Brightness, "set", ("value", 200)),
            ct);

        Assert.True(result.Success);
        var state = await harness.Adapter.GetStateAsync("virtual.light.01", ct);
        Assert.Equal(100, state.Values[Capability.Brightness]);
    }

    [Fact]
    public async Task Offline_fault_returns_offline()
    {
        var ct = TestContext.Current.CancellationToken;
        var harness = new Harness();
        await harness.Adapter.DiscoverAsync(ct);
        harness.Runtime.SetFault("virtual.light.01", VirtualFaultKind.Offline);

        var result = await harness.Adapter.ExecuteAsync(
            Command("virtual.light.01", Capability.Power, "on"),
            ct);

        Assert.False(result.Success);
        Assert.Equal(ErrorCodes.DeviceOffline, result.ErrorCode);
    }

    [Fact]
    public async Task Read_only_sensor_write_is_rejected()
    {
        var ct = TestContext.Current.CancellationToken;
        var harness = new Harness();
        await harness.Adapter.DiscoverAsync(ct);

        var result = await harness.Adapter.ExecuteAsync(
            Command("virtual.sensor.th.客厅", Capability.Temperature, "set", ("value", 30)),
            ct);

        Assert.False(result.Success);
        Assert.Equal(ErrorCodes.DeviceCapabilityReadOnly, result.ErrorCode);
    }

    [Fact]
    public async Task Watch_yields_initial_snapshots()
    {
        var ct = TestContext.Current.CancellationToken;
        var harness = new Harness();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(2));
        var snapshots = new List<AdapterEvent>();

        await foreach (var adapterEvent in harness.Adapter.WatchAsync(cts.Token))
        {
            snapshots.Add(adapterEvent);

            if (snapshots.Count >= 5)
            {
                break;
            }
        }

        Assert.Equal(5, snapshots.Count);
        Assert.All(snapshots, snapshot => Assert.True(snapshot.Snapshot.Online));
    }

    private static AdapterCommand Command(
        string externalId,
        Capability capability,
        string action,
        params (string Key, object? Value)[] parameters)
        => new(
            externalId,
            Guid.NewGuid(),
            capability,
            action,
            parameters.ToDictionary(item => item.Key, item => item.Value));

    private sealed class Harness
    {
        public Harness()
        {
            var clock = new FakeClock();
            Runtime = new VirtualDeviceRuntime(clock);
            Adapter = new VirtualDeviceAdapter(
                Runtime,
                Options.Create(new VirtualAdapterOptions
                {
                    Enabled = true,
                    SeedSampleHome = true,
                    LatencyMs = 0
                }),
                clock,
                NullLogger<VirtualDeviceAdapter>.Instance);
        }

        public VirtualDeviceRuntime Runtime { get; }

        public VirtualDeviceAdapter Adapter { get; }
    }
}
