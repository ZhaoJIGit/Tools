using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HomeAI.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HomeAI.IntegrationTests.Devices;

public sealed class DeviceApiTests : IClassFixture<TestWebAppFactory>
{
    private readonly TestWebAppFactory _factory;
    private readonly HttpClient _client;

    public DeviceApiTests(TestWebAppFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Lists_virtual_devices_and_controls_light()
    {
        var ct = TestContext.Current.CancellationToken;
        var homeId = await GetHomeIdAsync(ct);

        var list = await _client.GetFromJsonAsync<JsonElement>(
            $"/api/devices?homeId={homeId}&deviceType=Light&limit=5",
            ct);

        Assert.Equal(5, list.GetProperty("count").GetInt32());
        var light = list.GetProperty("devices")[0];
        var deviceId = light.GetProperty("id").GetGuid();
        Assert.False(string.IsNullOrWhiteSpace(light.GetProperty("roomId").GetString()));
        Assert.Equal("virtual", light.GetProperty("adapterKey").GetString());

        var detail = await _client.GetFromJsonAsync<JsonElement>(
            $"/api/devices/{deviceId}?homeId={homeId}",
            ct);
        Assert.Equal(deviceId, detail.GetProperty("id").GetGuid());
        Assert.Equal("virtual", detail.GetProperty("adapterKey").GetString());

        var response = await _client.PostAsJsonAsync(
            $"/api/devices/{deviceId}/commands",
            new { capability = "Power", action = "on", parameters = new { } },
            ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal("Succeeded", result.GetProperty("status").GetString());
        Assert.Equal("on", result.GetProperty("observedValues").GetProperty("Power").GetString());
    }

    private async Task<Guid> GetHomeIdAsync(CancellationToken cancellationToken)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HomeAIDbContext>();
        return await db.Homes.Select(home => home.Id).FirstAsync(cancellationToken);
    }
}
