using System.Net.Http.Json;
using System.Text.Json;
using HomeAI.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HomeAI.IntegrationTests.HomeState;

public sealed class HomeStateApiTests : IClassFixture<TestWebAppFactory>
{
    private readonly TestWebAppFactory _factory;
    private readonly HttpClient _client;

    public HomeStateApiTests(TestWebAppFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Returns_snapshot_environment_and_uses_short_cache()
    {
        var ct = TestContext.Current.CancellationToken;
        var homeId = await GetHomeIdAsync(ct);

        // 触发虚拟设备发现与状态刷新。
        await _client.GetFromJsonAsync<JsonElement>($"/api/devices?homeId={homeId}&limit=1", ct);

        var status = await _client.GetFromJsonAsync<JsonElement>(
            $"/api/home/status?homeId={homeId}",
            ct);

        Assert.Equal(homeId, status.GetProperty("homeId").GetGuid());
        Assert.Equal("Empty", status.GetProperty("occupancy").GetString());
        Assert.Equal("Locked", status.GetProperty("frontDoorLock").GetString());
        Assert.Equal("Normal", status.GetProperty("gas").GetString());
        Assert.True(status.GetProperty("devicesOnline").GetInt32() > 0);
        Assert.Equal(11, status.GetProperty("rooms").GetArrayLength());
        Assert.False(status.GetProperty("fromCache").GetBoolean());

        var cached = await _client.GetFromJsonAsync<JsonElement>(
            $"/api/home/status?homeId={homeId}",
            ct);

        Assert.True(cached.GetProperty("fromCache").GetBoolean());

        var environment = await _client.GetFromJsonAsync<JsonElement>(
            $"/api/home/environment?homeId={homeId}",
            ct);

        Assert.True(environment.GetProperty("rooms").GetArrayLength() > 0);
    }

    private async Task<Guid> GetHomeIdAsync(CancellationToken cancellationToken)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HomeAIDbContext>();
        return await db.Homes.Select(home => home.Id).FirstAsync(cancellationToken);
    }
}
