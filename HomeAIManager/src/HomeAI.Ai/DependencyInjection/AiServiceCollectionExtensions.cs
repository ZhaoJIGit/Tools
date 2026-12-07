using System.Net;
using HomeAI.Ai.Abstractions;
using HomeAI.Ai.Agent;
using HomeAI.Ai.Configuration;
using HomeAI.Ai.Conversations;
using HomeAI.Ai.Decision;
using HomeAI.Ai.Providers;
using HomeAI.Ai.Tools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace HomeAI.Ai.DependencyInjection;

public static class AiServiceCollectionExtensions
{
    public static IServiceCollection AddAiCore(
        this IServiceCollection services,
        AiOptions options)
    {
        services.AddSingleton<IOptions<AiOptions>>(Options.Create(options));

        services.AddHttpClient(ChatModelProviderFactory.HttpClientName, (sp, client) =>
            {
                var configured = sp.GetRequiredService<IOptions<AiOptions>>().Value;
                client.Timeout = TimeSpan.FromSeconds(Math.Clamp(configured.RequestTimeoutSeconds, 1, 300));
                // 部分代理/CDN 对 HTTP/2 或长连接复用不稳定，优先使用 HTTP/1.1。
                client.DefaultRequestVersion = HttpVersion.Version11;
                client.DefaultVersionPolicy = HttpVersionPolicy.RequestVersionOrLower;
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                ConnectTimeout = TimeSpan.FromSeconds(10),
                PooledConnectionLifetime = TimeSpan.FromMinutes(2),
                PooledConnectionIdleTimeout = TimeSpan.FromSeconds(30),
                AutomaticDecompression = DecompressionMethods.All,
                UseCookies = false
            });

        services.TryAddSingleton(ChatModelProviderRegistry.CreateDefault(options.MaxRetries));
        services.TryAddScoped<IChatModelProviderFactory, ChatModelProviderFactory>();
        services.TryAddSingleton<ITokenEstimator, TokenEstimator>();
        services.TryAddScoped<IContextBuilder, ContextBuilder>();
        services.TryAddScoped<IConversationSummarizer, ModelConversationSummarizer>();
        services.TryAddScoped<ConversationService>();
        services.TryAddScoped<IToolRegistry, ToolRegistry>();
        services.TryAddSingleton<ConfirmationService>();
        services.TryAddSingleton<IExecutionVerifier, ExecutionVerifier>();
        services.TryAddSingleton<SuggestionService>();
        services.TryAddScoped<IAgentOrchestrator, AgentOrchestrator>();

        return services;
    }
}
