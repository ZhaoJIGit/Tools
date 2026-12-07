using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using HomeAI.Ai.Abstractions;
using HomeAI.Ai.Models;
using HomeAI.Infrastructure.Persistence;
using HomeAI.TestSupport.Ai;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace HomeAI.IntegrationTests.Performance;

[Collection(PerformanceCollection.Name)]
public sealed class ChatConcurrencyTests
{
    [Fact]
    public async Task Fifty_concurrent_chat_streams_complete_without_errors()
    {
        var ct = TestContext.Current.CancellationToken;

        using var baseFactory = new TestWebAppFactory();
        using var factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IChatModelProviderFactory>();
                services.AddSingleton<IChatModelProviderFactory>(
                    new StaticChatModelProviderFactory(new FixedTextProvider()));
            });
        });

        using var client = factory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(120);

        var homeId = await GetHomeIdAsync(factory.Services, ct);

        var requests = Enumerable.Range(0, 50)
            .Select(index => SendAsync(client, homeId, index, ct))
            .ToArray();

        var bodies = await Task.WhenAll(requests);

        Assert.All(bodies, body =>
        {
            Assert.Contains("\"type\":\"done\"", body, StringComparison.Ordinal);
            Assert.DoesNotContain("\"type\":\"error\"", body, StringComparison.Ordinal);
        });
    }

    private static async Task<string> SendAsync(
        HttpClient client,
        Guid homeId,
        int index,
        CancellationToken cancellationToken)
    {
        var response = await client.PostAsJsonAsync(
            "/api/chat/messages/stream",
            new { homeId, content = $"并发对话 {index}" },
            cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    private static async Task<Guid> GetHomeIdAsync(
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HomeAIDbContext>();
        return await db.Homes.Select(home => home.Id).FirstAsync(cancellationToken);
    }

    private sealed class FixedTextProvider : IChatModelProvider
    {
        public string ProviderKey => "fixed";

        public ModelCapabilities Capabilities => ModelCapabilities.Default with
        {
            SupportsToolCalling = false
        };

        public async IAsyncEnumerable<ChatStreamEvent> StreamAsync(
            ChatRequest request,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Yield();

            yield return new ChatStreamEvent.ContentDelta("并发回复");
            yield return new ChatStreamEvent.Completed(
                ChatFinishReason.Stop,
                new ChatUsage(1, 1));
        }
    }
}
