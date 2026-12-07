using System.Diagnostics;
using HomeAI.Api.Realtime;
using HomeAI.Devices.Control;
using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;
using HomeAI.TestSupport;

namespace HomeAI.IntegrationTests.Performance;

[Collection(PerformanceCollection.Name)]
public sealed class RealtimePerformanceTests
{
    [Fact]
    public async Task Thousand_device_events_p95_under_100ms()
    {
        const int count = 1000;
        var ct = TestContext.Current.CancellationToken;

        var clock = new FakeClock();
        var hub = new RealtimeHub(clock);
        var store = new DeviceStateStore();
        var registration = hub.Register();
        hub.Subscribe(registration.Id, ["device.state"]);

        var deviceId = Guid.NewGuid();
        var latencies = new List<double>(count);

        for (var index = 0; index < count; index++)
        {
            var started = Stopwatch.GetTimestamp();

            store.Apply(new DeviceState(
                deviceId,
                Online: true,
                new Dictionary<Capability, object?>
                {
                    [Capability.Power] = index % 2 == 0 ? "on" : "off",
                    [Capability.Brightness] = index % 100
                },
                clock.UtcNow,
                "performance"));

            await hub.PublishAsync("device.state", new { index }, ct);

            latencies.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);

            while (registration.Reader.TryRead(out _))
            {
            }
        }

        latencies.Sort();
        var p95 = latencies[(int)(count * 0.95) - 1];

        Assert.True(p95 < 100, $"设备事件处理 P95={p95:F2}ms，超过 100ms");
    }

    [Fact]
    public async Task Slow_websocket_client_buffer_is_bounded()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new FakeClock();
        var hub = new RealtimeHub(clock);
        var registration = hub.Register();
        hub.Subscribe(registration.Id, ["device.state"]);

        for (var index = 0; index < 2000; index++)
        {
            await hub.PublishAsync("device.state", new { index }, ct);
        }

        var buffered = 0;

        while (registration.Reader.TryRead(out _))
        {
            buffered++;
        }

        Assert.InRange(buffered, 1, 500);
    }
}
