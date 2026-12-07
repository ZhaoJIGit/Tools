using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HomeAI.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HomeAI.IntegrationTests.Scenes;

public sealed class SceneApiTests : IClassFixture<TestWebAppFactory>
{
    private readonly TestWebAppFactory _factory;
    private readonly HttpClient _client;

    public SceneApiTests(TestWebAppFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Lists_and_executes_builtin_scene()
    {
        var ct = TestContext.Current.CancellationToken;
        var homeId = await GetHomeIdAsync(ct);

        // 先触发设备发现与入库，场景种子才能绑定设备。
        await _client.GetFromJsonAsync<JsonElement>($"/api/devices?homeId={homeId}&limit=1", ct);

        var scenes = await _client.GetFromJsonAsync<JsonElement>($"/api/scenes?homeId={homeId}", ct);
        Assert.Equal(8, scenes.GetProperty("count").GetInt32());

        var list = scenes.GetProperty("scenes").EnumerateArray().ToList();
        var homeScene = list.Single(scene => scene.GetProperty("name").GetString() == "回家模式");
        var sceneId = homeScene.GetProperty("id").GetGuid();

        var response = await _client.PostAsync(
            $"/api/scenes/{sceneId}/execute?homeId={homeId}",
            content: null,
            ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal("Succeeded", result.GetProperty("status").GetString());
        Assert.True(result.GetProperty("steps").GetArrayLength() > 0);
    }

    [Fact]
    public async Task Returns_scene_detail_with_actions()
    {
        var ct = TestContext.Current.CancellationToken;
        var homeId = await GetHomeIdAsync(ct);

        await _client.GetFromJsonAsync<JsonElement>($"/api/devices?homeId={homeId}&limit=1", ct);
        var scenes = await _client.GetFromJsonAsync<JsonElement>($"/api/scenes?homeId={homeId}", ct);
        var homeScene = scenes.GetProperty("scenes").EnumerateArray()
            .Single(scene => scene.GetProperty("name").GetString() == "回家模式");
        var sceneId = homeScene.GetProperty("id").GetGuid();

        var detail = await _client.GetFromJsonAsync<JsonElement>(
            $"/api/scenes/{sceneId}?homeId={homeId}",
            ct);

        Assert.Equal("回家模式", detail.GetProperty("name").GetString());
        Assert.True(detail.GetProperty("actions").GetArrayLength() > 0);

        var action = detail.GetProperty("actions").EnumerateArray().First();
        Assert.False(string.IsNullOrWhiteSpace(action.GetProperty("capability").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(action.GetProperty("action").GetString()));
    }

    private async Task<Guid> GetHomeIdAsync(CancellationToken cancellationToken)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HomeAIDbContext>();
        return await db.Homes.Select(home => home.Id).FirstAsync(cancellationToken);
    }
}
