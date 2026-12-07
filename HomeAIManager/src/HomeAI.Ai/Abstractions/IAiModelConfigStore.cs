using HomeAI.Ai.Models;

namespace HomeAI.Ai.Abstractions;

public interface IAiModelConfigStore
{
    /// <summary>
    /// 获取指定配置；<paramref name="modelConfigId"/> 为空时返回默认启用配置。
    /// 无配置时返回 null，由工厂转换为明确错误。
    /// </summary>
    Task<AiModelConfigSnapshot?> GetAsync(
        Guid? modelConfigId,
        CancellationToken cancellationToken = default);
}

public interface ISecretResolver
{
    /// <summary>
    /// 按环境变量优先、密文兜底的顺序解析密钥。不得记录返回值。
    /// </summary>
    Task<string?> ResolveAsync(
        string? apiKeyEnvVar,
        string? apiKeyCiphertext,
        CancellationToken cancellationToken = default);
}
