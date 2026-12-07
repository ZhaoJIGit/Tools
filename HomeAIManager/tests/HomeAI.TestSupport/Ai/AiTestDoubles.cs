using HomeAI.Ai.Abstractions;
using HomeAI.Ai.Models;

namespace HomeAI.TestSupport.Ai;

public sealed class StubAiModelConfigStore : IAiModelConfigStore
{
    public AiModelConfigSnapshot? Config { get; set; }

    public Guid? LastRequestedId { get; private set; }

    public Task<AiModelConfigSnapshot?> GetAsync(
        Guid? modelConfigId,
        CancellationToken cancellationToken = default)
    {
        LastRequestedId = modelConfigId;
        return Task.FromResult(Config);
    }
}

public sealed class StaticSecretResolver : ISecretResolver
{
    public string? Secret { get; set; }

    public Task<string?> ResolveAsync(
        string? apiKeyEnvVar,
        string? apiKeyCiphertext,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Secret);
    }
}
