using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HomeAI.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HomeAI.IntegrationTests.HomeState;

public sealed class HouseholdApiTests : IClassFixture<TestWebAppFactory>
{
    private readonly TestWebAppFactory _factory;
    private readonly HttpClient _client;

    public HouseholdApiTests(TestWebAppFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Member_preference_and_memory_crud_flow()
    {
        var ct = TestContext.Current.CancellationToken;
        var homeId = await GetHomeIdAsync(ct);

        var memberCreate = await _client.PostAsJsonAsync(
            $"/api/members?homeId={homeId}",
            new { displayName = "测试成员", role = "Member", isActive = true },
            ct);

        Assert.Equal(HttpStatusCode.Created, memberCreate.StatusCode);
        var member = await memberCreate.Content.ReadFromJsonAsync<JsonElement>(ct);
        var memberId = member.GetProperty("id").GetGuid();

        var members = await _client.GetFromJsonAsync<JsonElement>(
            $"/api/members?homeId={homeId}&includeInactive=true",
            ct);
        Assert.Contains(members.EnumerateArray(), item => item.GetProperty("id").GetGuid() == memberId);

        var preference = await _client.PutAsJsonAsync(
            $"/api/preferences?homeId={homeId}",
            new
            {
                memberId,
                key = "temperature",
                value = 26,
                source = "Explicit",
                confidence = 1.0
            },
            ct);

        Assert.Equal(HttpStatusCode.OK, preference.StatusCode);
        var saved = await preference.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal("temperature", saved.GetProperty("key").GetString());
        Assert.Equal("Explicit", saved.GetProperty("source").GetString());
        Assert.Equal("26", saved.GetProperty("valueJson").GetString());

        var inferred = await _client.PutAsJsonAsync(
            $"/api/preferences?homeId={homeId}",
            new
            {
                memberId,
                key = "volume",
                value = 30,
                source = "Inferred",
                confidence = 0.5
            },
            ct);
        Assert.Equal(HttpStatusCode.OK, inferred.StatusCode);

        var explicitOnly = await _client.GetFromJsonAsync<JsonElement>(
            $"/api/preferences?homeId={homeId}&memberId={memberId}&explicitOnly=true",
            ct);
        Assert.Single(explicitOnly.EnumerateArray());
        Assert.Equal("temperature", explicitOnly[0].GetProperty("key").GetString());

        var memoryCreate = await _client.PostAsJsonAsync(
            $"/api/memory?homeId={homeId}",
            new
            {
                memberId,
                fact = "测试成员喜欢暖色灯光",
                tags = new[] { "灯光" },
                confidence = 0.8,
                sourceConversationId = (Guid?)null
            },
            ct);

        Assert.Equal(HttpStatusCode.Created, memoryCreate.StatusCode);
        var memory = await memoryCreate.Content.ReadFromJsonAsync<JsonElement>(ct);
        var memoryId = memory.GetProperty("id").GetGuid();
        Assert.Equal(0.8, memory.GetProperty("confidence").GetDouble());

        var memoryList = await _client.GetFromJsonAsync<JsonElement>(
            $"/api/memory?homeId={homeId}&memberId={memberId}",
            ct);
        Assert.Contains(memoryList.EnumerateArray(), item => item.GetProperty("id").GetGuid() == memoryId);

        var deleteMemory = await _client.DeleteAsync($"/api/memory/{memoryId}?homeId={homeId}", ct);
        Assert.Equal(HttpStatusCode.NoContent, deleteMemory.StatusCode);

        var deletePreference = await _client.DeleteAsync(
            $"/api/preferences?homeId={homeId}&memberId={memberId}&key=temperature",
            ct);
        Assert.Equal(HttpStatusCode.NoContent, deletePreference.StatusCode);

        var deactivate = await _client.DeleteAsync($"/api/members/{memberId}?homeId={homeId}", ct);
        Assert.Equal(HttpStatusCode.NoContent, deactivate.StatusCode);
    }

    private async Task<Guid> GetHomeIdAsync(CancellationToken cancellationToken)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HomeAIDbContext>();
        return await db.Homes.Select(home => home.Id).FirstAsync(cancellationToken);
    }
}
