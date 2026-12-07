using HomeAI.Ai.Abstractions;
using HomeAI.Ai.Models;
using HomeAI.Ai.Providers.OpenAiCompatible;
using HomeAI.Shared.Exceptions;
using HomeAI.Shared.Results;
using Microsoft.Extensions.Logging;

namespace HomeAI.Ai.Providers;

/// <summary>
/// Provider 显式注册表，不做反射扫描。业务层只通过工厂创建实例。
/// </summary>
public sealed class ChatModelProviderRegistry
{
    private readonly Dictionary<
        string,
        Func<AiModelConfigSnapshot, string, HttpClient, ILoggerFactory, IChatModelProvider>> _factories =
        new(StringComparer.OrdinalIgnoreCase);

    public ChatModelProviderRegistry Register(
        string providerKey,
        Func<AiModelConfigSnapshot, string, HttpClient, ILoggerFactory, IChatModelProvider> factory)
    {
        if (!_factories.TryAdd(providerKey, factory))
        {
            throw new InvalidOperationException($"重复注册模型 Provider：{providerKey}");
        }

        return this;
    }

    public IChatModelProvider Create(
        AiModelConfigSnapshot config,
        string apiKey,
        HttpClient httpClient,
        ILoggerFactory loggerFactory)
    {
        if (!_factories.TryGetValue(config.ProviderKey, out var factory))
        {
            throw new ProviderException(
                ErrorCodes.AiNotConfigured,
                $"未知模型 Provider：{config.ProviderKey}",
                config.ProviderKey,
                retryable: false);
        }

        return factory(config, apiKey, httpClient, loggerFactory);
    }

    public static ChatModelProviderRegistry CreateDefault(int maxRetries = 2)
    {
        return new ChatModelProviderRegistry()
            .Register(
                "deepseek",
                (config, apiKey, httpClient, loggerFactory) => new OpenAiCompatibleChatProvider(
                    config,
                    apiKey,
                    httpClient,
                    WireDialect.DeepSeek,
                    loggerFactory.CreateLogger<OpenAiCompatibleChatProvider>(),
                    maxRetries: maxRetries))
            .Register(
                "openai-compatible",
                (config, apiKey, httpClient, loggerFactory) => new OpenAiCompatibleChatProvider(
                    config,
                    apiKey,
                    httpClient,
                    WireDialect.OpenAiCompatible,
                    loggerFactory.CreateLogger<OpenAiCompatibleChatProvider>(),
                    maxRetries: maxRetries));
    }
}
