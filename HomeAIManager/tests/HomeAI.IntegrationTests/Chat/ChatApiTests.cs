using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HomeAI.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HomeAI.IntegrationTests.Chat;

public sealed class ChatApiTests : IClassFixture<TestWebAppFactory>
{
    private readonly TestWebAppFactory _factory;
    private readonly HttpClient _client;

    public ChatApiTests(TestWebAppFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Model_config_crud_masks_keys_and_sets_default()
    {
        var ct = TestContext.Current.CancellationToken;
        var create = await _client.PostAsJsonAsync(
            "/api/ai-models",
            new
            {
                name = "DeepSeek Flash",
                providerKey = "deepseek",
                baseUrl = "https://api.deepseek.com",
                model = "deepseek-flash",
                apiKeyEnvVar = "DEEPSEEK_API_KEY",
                temperature = 0.2,
                maxTokens = 1024,
                thinkingMode = "Disabled",
                reasoningEffort = (string?)null,
                supportsTools = true,
                enabled = true
            },
            ct);

        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var created = await create.Content.ReadFromJsonAsync<JsonElement>(ct);
        var id = created.GetProperty("id").GetGuid();
        Assert.True(created.GetProperty("hasApiKey").GetBoolean());
        Assert.False(created.TryGetProperty("apiKeyCiphertext", out _));

        var list = await _client.GetFromJsonAsync<JsonElement>("/api/ai-models", ct);
        Assert.Equal(1, list.GetArrayLength());
        Assert.True(list[0].GetProperty("isDefault").GetBoolean());

        var setDefault = await _client.PostAsync($"/api/ai-models/{id}/default", null, ct);
        Assert.Equal(HttpStatusCode.OK, setDefault.StatusCode);

        var deleted = await _client.DeleteAsync($"/api/ai-models/{id}", ct);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        var empty = await _client.GetFromJsonAsync<JsonElement>("/api/ai-models", ct);
        Assert.Equal(0, empty.GetArrayLength());
    }

    [Fact]
    public async Task Chat_stream_returns_error_event_when_no_model_config_exists()
    {
        var ct = TestContext.Current.CancellationToken;
        await DeleteAllModelsAsync(ct);
        var homeId = await GetHomeIdAsync(ct);

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/chat/messages/stream")
        {
            Content = JsonContent.Create(new { homeId, content = "你好" })
        };
        request.Headers.Accept.ParseAdd("text/event-stream");

        var response = await _client.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"type\":\"error\"", body, StringComparison.Ordinal);
        Assert.Contains("ai.not_configured", body, StringComparison.Ordinal);
    }

    private async Task<Guid> GetHomeIdAsync(CancellationToken cancellationToken)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HomeAIDbContext>();
        return await db.Homes.Select(home => home.Id).FirstAsync(cancellationToken);
    }

    private async Task DeleteAllModelsAsync(CancellationToken cancellationToken)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HomeAIDbContext>();
        var models = await db.AiModelConfigs.ToListAsync(cancellationToken);
        db.AiModelConfigs.RemoveRange(models);
        await db.SaveChangesAsync(cancellationToken);
    }
}
