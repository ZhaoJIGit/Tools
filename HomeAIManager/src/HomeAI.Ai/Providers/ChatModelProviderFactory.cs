using HomeAI.Ai.Abstractions;
using HomeAI.Ai.Providers;
using HomeAI.Shared.Exceptions;
using HomeAI.Shared.Results;
using Microsoft.Extensions.Logging;

namespace HomeAI.Ai.Providers;

public sealed class ChatModelProviderFactory : IChatModelProviderFactory
{
    public const string HttpClientName = "ai";

    private readonly IAiModelConfigStore _configStore;
    private readonly ISecretResolver _secretResolver;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ChatModelProviderRegistry _registry;
    private readonly ILoggerFactory _loggerFactory;

    public ChatModelProviderFactory(
        IAiModelConfigStore configStore,
        ISecretResolver secretResolver,
        IHttpClientFactory httpClientFactory,
        ChatModelProviderRegistry registry,
        ILoggerFactory loggerFactory)
    {
        _configStore = configStore;
        _secretResolver = secretResolver;
        _httpClientFactory = httpClientFactory;
        _registry = registry;
        _loggerFactory = loggerFactory;
    }

    public async Task<IChatModelProvider> CreateAsync(
        Guid? modelConfigId,
        CancellationToken cancellationToken = default)
    {
        var config = await _configStore.GetAsync(modelConfigId, cancellationToken);

        if (config is null)
        {
            throw new ProviderException(
                ErrorCodes.AiNotConfigured,
                "未配置可用模型，请先在 AI 模型管理中添加并启用",
                providerKey: null,
                retryable: false);
        }

        if (!config.Enabled)
        {
            throw new ProviderException(
                ErrorCodes.AiNotConfigured,
                $"模型配置「{config.Name}」已禁用",
                config.ProviderKey,
                retryable: false);
        }

        var apiKey = await _secretResolver.ResolveAsync(
            config.ApiKeyEnvVar,
            config.ApiKeyCiphertext,
            cancellationToken);

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new ProviderException(
                ErrorCodes.AiUnauthorized,
                $"模型「{config.Name}」缺少 API Key，请设置环境变量",
                config.ProviderKey,
                retryable: false);
        }

        var httpClient = _httpClientFactory.CreateClient(HttpClientName);
        return _registry.Create(config, apiKey, httpClient, _loggerFactory);
    }
}
