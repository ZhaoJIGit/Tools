using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HomeAI.Devices.Abstractions;
using HomeAI.Devices.Models;
using HomeAI.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HomeAI.IntegrationTests.Devices;

/// <summary>设备离线时不返回假成功，命令接口保持结构化错误。</summary>
public sealed class DeviceResilienceTests : IDisposable
{
    private readonly TestWebAppFactory _factory = new();
    private readonly HttpClient _client;

    public DeviceResilienceTests()
    {
        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task Offline_device_command_reports_offline_without_success()
    {
        var ct = TestContext.Current.CancellationToken;
        var homeId = await GetHomeIdAsync(ct);
        var device = await FindDeviceAsync(homeId, "客厅主灯", ct);
        var states = _factory.Services.GetRequiredService<IDeviceStateStore>();

        states.Apply(new DeviceState(
            device.Id,
            Online: false,
            device.Values,
            DateTimeOffset.UtcNow,
            "test-offline"));

        var response = await _client.PostAsJsonAsync(
            $"/api/devices/{device.Id}/commands",
            new { capability = "Power", action = "on", parameters = new { } },
            ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>(ct);

        Assert.Equal("Offline", result.GetProperty("status").GetString());
        Assert.Equal("device.offline", result.GetProperty("errorCode").GetString());
        Assert.False(result.GetProperty("isSuccess").GetBoolean());
    }

    private async Task<Guid> GetHomeIdAsync(CancellationToken cancellationToken)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HomeAIDbContext>();
        return await db.Homes.Select(home => home.Id).FirstAsync(cancellationToken);
    }

    private async Task<DeviceSummary> FindDeviceAsync(
        Guid homeId,
        string name,
        CancellationToken cancellationToken)
    {
        using var scope = _factory.Services.CreateScope();
        var query = scope.ServiceProvider.GetRequiredService<IDeviceQueryService>();
        var device = await query.FindAsync(homeId, name, cancellationToken);

        Assert.NotNull(device);
        return device!;
    }
}
