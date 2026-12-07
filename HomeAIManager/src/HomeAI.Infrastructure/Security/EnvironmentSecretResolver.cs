using HomeAI.Ai.Abstractions;
using HomeAI.Shared.Exceptions;
using HomeAI.Shared.Results;

namespace HomeAI.Infrastructure.Security;

/// <summary>
/// 环境变量优先的密钥解析。密文解密在 F2-06 接入 DataProtection 前明确拒绝，避免静默失败。
/// </summary>
public sealed class EnvironmentSecretResolver : ISecretResolver
{
    public Task<string?> ResolveAsync(
        string? apiKeyEnvVar,
        string? apiKeyCiphertext,
        CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(apiKeyEnvVar))
        {
            var value = Environment.GetEnvironmentVariable(apiKeyEnvVar);
            if (!string.IsNullOrWhiteSpace(value))
            {
                return Task.FromResult<string?>(value);
            }
        }

        if (!string.IsNullOrWhiteSpace(apiKeyCiphertext))
        {
            throw new ProviderException(
                ErrorCodes.AiNotConfigured,
                "密文密钥解密将在 F2-06 接入，请先使用环境变量",
                providerKey: null,
                retryable: false);
        }

        return Task.FromResult<string?>(null);
    }
}
