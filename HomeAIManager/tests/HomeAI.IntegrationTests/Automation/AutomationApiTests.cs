using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HomeAI.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HomeAI.IntegrationTests.Automation;

public sealed class AutomationApiTests : IClassFixture<TestWebAppFactory>
{
    private readonly TestWebAppFactory _factory;
    private readonly HttpClient _client;

    public AutomationApiTests(TestWebAppFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Creates_updates_toggles_and_deletes_rule_with_conflict_policy()
    {
        var ct = TestContext.Current.CancellationToken;
        var homeId = await GetHomeIdAsync(ct);
        var name = $"测试规则-{Guid.NewGuid():N}";

        var create = await _client.PostAsJsonAsync("/api/automations", new
        {
            homeId,
            name,
            enabled = true,
            priority = 65,
            trigger = new { type = "time", at = "07:00", days = new[] { "Mon", "Tue" } },
            conditions = (object?)null,
            actions = new object[]
            {
                new { type = "notify", message = "起床提醒" },
                new { type = "delay", seconds = 30 }
            },
            continueOnError = false,
            cooldownSeconds = 120,
            maxRunsPerHour = 3,
            conflictPolicy = "Queue"
        }, ct);

        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var created = await create.Content.ReadFromJsonAsync<JsonElement>(ct);
        var id = created.GetProperty("id").GetGuid();
        Assert.Equal("Queue", created.GetProperty("conflictPolicy").GetString());

        var list = await _client.GetFromJsonAsync<JsonElement>($"/api/automations?homeId={homeId}", ct);
        var item = list.EnumerateArray().Single(rule => rule.GetProperty("id").GetGuid() == id);
        Assert.Equal("Queue", item.GetProperty("conflictPolicy").GetString());
        Assert.Equal("time", item.GetProperty("trigger").GetProperty("type").GetString());

        var update = await _client.PutAsJsonAsync($"/api/automations/{id}", new
        {
            homeId,
            name = $"{name}-改",
            enabled = true,
            priority = 70,
            trigger = new { type = "scene", sceneId = Guid.NewGuid() },
            conditions = (object?)null,
            actions = new object[] { new { type = "notify", message = "更新" } },
            continueOnError = true,
            cooldownSeconds = 0,
            maxRunsPerHour = (int?)null,
            conflictPolicy = "Override"
        }, ct);

        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var updated = await update.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal("Override", updated.GetProperty("conflictPolicy").GetString());
        Assert.Equal(70, updated.GetProperty("priority").GetInt32());

        var toggle = await _client.PostAsync($"/api/automations/{id}/toggle", null, ct);
        Assert.Equal(HttpStatusCode.OK, toggle.StatusCode);
        var toggled = await toggle.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.False(toggled.GetProperty("enabled").GetBoolean());

        var runs = await _client.GetFromJsonAsync<JsonElement>($"/api/automations/runs?homeId={homeId}", ct);
        Assert.Equal(JsonValueKind.Array, runs.ValueKind);

        var delete = await _client.DeleteAsync($"/api/automations/{id}", ct);
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
    }

    private async Task<Guid> GetHomeIdAsync(CancellationToken cancellationToken)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HomeAIDbContext>();
        return await db.Homes.Select(home => home.Id).FirstAsync(cancellationToken);
    }
}
