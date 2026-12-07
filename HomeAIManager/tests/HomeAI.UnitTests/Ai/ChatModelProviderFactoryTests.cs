using HomeAI.Ai.Abstractions;
using HomeAI.Ai.Models;
using HomeAI.Ai.Providers;
using HomeAI.Shared.Exceptions;
using HomeAI.Shared.Results;
using HomeAI.TestSupport;
using HomeAI.TestSupport.Ai;
using Microsoft.Extensions.Logging.Abstractions;

namespace HomeAI.UnitTests.Ai;

public sealed class ChatModelProviderFactoryTests
{
    [Fact]
    public async Task Creates_provider_through_registry()
    {
        var ct = TestContext.Current.CancellationToken;
        var store = new StubAiModelConfigStore { Config = Config() };
        var secrets = new StaticSecretResolver { Secret = "sk-test" };
        var registry = new ChatModelProviderRegistry()
            .Register("test", (_, _, _, _) => new ScriptedChatModelProvider { ProviderKey = "test" });

        var factory = CreateFactory(store, secrets, registry);

        var provider = await factory.CreateAsync(null, ct);

        Assert.IsType<ScriptedChatModelProvider>(provider);
        Assert.Equal("test", provider.ProviderKey);
        Assert.Null(store.LastRequestedId);
    }

    [Fact]
    public async Task Missing_config_is_not_configured()
    {
        var ct = TestContext.Current.CancellationToken;
        var factory = CreateFactory(
            new StubAiModelConfigStore(),
            new StaticSecretResolver { Secret = "sk-test" },
            new ChatModelProviderRegistry());

        var exception = await Assert.ThrowsAsync<ProviderException>(
            () => factory.CreateAsync(null, ct));

        Assert.Equal(ErrorCodes.AiNotConfigured, exception.Code);
    }

    [Fact]
    public async Task Disabled_config_is_not_configured()
    {
        var ct = TestContext.Current.CancellationToken;
        var store = new StubAiModelConfigStore { Config = Config(enabled: false) };
        var factory = CreateFactory(
            store,
            new StaticSecretResolver { Secret = "sk-test" },
            new ChatModelProviderRegistry());

        var exception = await Assert.ThrowsAsync<ProviderException>(
            () => factory.CreateAsync(null, ct));

        Assert.Equal(ErrorCodes.AiNotConfigured, exception.Code);
        Assert.Contains("禁用", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_secret_is_unauthorized()
    {
        var ct = TestContext.Current.CancellationToken;
        var store = new StubAiModelConfigStore { Config = Config() };
        var factory = CreateFactory(
            store,
            new StaticSecretResolver { Secret = null },
            new ChatModelProviderRegistry());

        var exception = await Assert.ThrowsAsync<ProviderException>(
            () => factory.CreateAsync(null, ct));

        Assert.Equal(ErrorCodes.AiUnauthorized, exception.Code);
    }

    [Fact]
    public async Task Unknown_provider_is_rejected()
    {
        var ct = TestContext.Current.CancellationToken;
        var store = new StubAiModelConfigStore
        {
            Config = Config(providerKey: "unknown")
        };
        var factory = CreateFactory(
            store,
            new StaticSecretResolver { Secret = "sk-test" },
            new ChatModelProviderRegistry());

        var exception = await Assert.ThrowsAsync<ProviderException>(
            () => factory.CreateAsync(null, ct));

        Assert.Equal(ErrorCodes.AiNotConfigured, exception.Code);
        Assert.Contains("unknown", exception.Message, StringComparison.Ordinal);
    }

    private static ChatModelProviderFactory CreateFactory(
        IAiModelConfigStore store,
        ISecretResolver secrets,
        ChatModelProviderRegistry registry)
    {
        return new ChatModelProviderFactory(
            store,
            secrets,
            new StaticHttpClientFactory(new HttpClient()),
            registry,
            NullLoggerFactory.Instance);
    }

    private static AiModelConfigSnapshot Config(
        string providerKey = "test",
        bool enabled = true)
        => new(
            Guid.NewGuid(),
            "测试模型",
            providerKey,
            "https://api.deepseek.com",
            "deepseek-flash",
            "DEEPSEEK_API_KEY",
            null,
            Temperature: 0.2,
            MaxTokens: 256,
            ThinkingMode.Disabled,
            ReasoningEffort: null,
            SupportsTools: true,
            Enabled: enabled);
}
