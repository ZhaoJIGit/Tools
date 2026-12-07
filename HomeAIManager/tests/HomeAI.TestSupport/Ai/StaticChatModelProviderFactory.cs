using HomeAI.Ai.Abstractions;

namespace HomeAI.TestSupport.Ai;

public sealed class StaticChatModelProviderFactory : IChatModelProviderFactory
{
    public IChatModelProvider Provider { get; set; }

    public Guid? LastModelConfigId { get; private set; }

    public StaticChatModelProviderFactory(IChatModelProvider provider)
    {
        Provider = provider;
    }

    public Task<IChatModelProvider> CreateAsync(
        Guid? modelConfigId,
        CancellationToken cancellationToken = default)
    {
        LastModelConfigId = modelConfigId;
        return Task.FromResult(Provider);
    }
}
