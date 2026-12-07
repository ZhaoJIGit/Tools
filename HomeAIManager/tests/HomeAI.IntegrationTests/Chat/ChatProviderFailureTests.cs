using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using HomeAI.Ai.Abstractions;
using HomeAI.Ai.Models;
using HomeAI.Infrastructure.Persistence;
using HomeAI.Shared.Exceptions;
using HomeAI.Shared.Results;
using HomeAI.TestSupport.Ai;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace HomeAI.IntegrationTests.Chat;

public sealed class ChatProviderFailureTests
{
    [Fact]
    public async Task Provider_connection_failure_is_returned_as_sse_error()
    {
        var ct = TestContext.Current.CancellationToken;

        using var baseFactory = new TestWebAppFactory();
        using var factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IChatModelProviderFactory>();
                services.AddSingleton<IChatModelProviderFactory>(
                    new StaticChatModelProviderFactory(new FailingProvider()));
            });
        });

        using var client = factory.CreateClient();
        var homeId = await GetHomeIdAsync(factory.Services, ct);

        var response = await client.PostAsJsonAsync(
            "/api/chat/messages/stream",
            new { homeId, content = "测试模型断线" },
            ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadAsStringAsync(ct);

        Assert.Contains("\"type\":\"error\"", body, StringComparison.Ordinal);
        Assert.Contains(ErrorCodes.AiProviderUnavailable, body, StringComparison.Ordinal);
        Assert.Contains("\"retryable\":true", body, StringComparison.Ordinal);
        Assert.DoesNotContain("An unhandled exception", body, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<Guid> GetHomeIdAsync(
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HomeAIDbContext>();
        return await db.Homes.Select(home => home.Id).FirstAsync(cancellationToken);
    }

    private sealed class FailingProvider : IChatModelProvider
    {
        public string ProviderKey => "failing";

        public ModelCapabilities Capabilities => ModelCapabilities.Default;

        public async IAsyncEnumerable<ChatStreamEvent> StreamAsync(
            ChatRequest request,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Yield();

            throw new ProviderException(
                ErrorCodes.AiProviderUnavailable,
                "无法连接模型服务",
                ProviderKey,
                retryable: true,
                innerException: new HttpRequestException("SSL connection failed"));

#pragma warning disable CS0162
            yield break;
#pragma warning restore CS0162
        }
    }
}
