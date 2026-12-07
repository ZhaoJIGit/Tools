using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HomeAI.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HomeAI.IntegrationTests.Ai;

public sealed class DecisionApiTests : IClassFixture<TestWebAppFactory>
{
    private readonly TestWebAppFactory _factory;
    private readonly HttpClient _client;

    public DecisionApiTests(TestWebAppFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Suggestions_and_tool_invocations_are_available()
    {
        var ct = TestContext.Current.CancellationToken;
        var homeId = await GetHomeIdAsync(ct);

        await _client.GetFromJsonAsync<JsonElement>($"/api/devices?homeId={homeId}&limit=1", ct);

        var suggestions = await _client.GetFromJsonAsync<JsonElement>(
            $"/api/suggestions?homeId={homeId}",
            ct);
        Assert.Equal(JsonValueKind.Array, suggestions.ValueKind);

        var dismiss = await _client.PostAsync(
            $"/api/suggestions/gas_alert/dismiss?homeId={homeId}",
            null,
            ct);
        Assert.Equal(HttpStatusCode.NoContent, dismiss.StatusCode);

        var invocations = await _client.GetFromJsonAsync<JsonElement>(
            "/api/tool-invocations?limit=10",
            ct);
        Assert.Equal(JsonValueKind.Array, invocations.ValueKind);
    }

    private async Task<Guid> GetHomeIdAsync(CancellationToken cancellationToken)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HomeAIDbContext>();
        return await db.Homes.Select(home => home.Id).FirstAsync(cancellationToken);
    }
}
