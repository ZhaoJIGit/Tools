using HomeAI.Ai.Models;

namespace HomeAI.Ai.Models;

/// <summary>
/// 模型配置的快照，与数据库实体解耦；Provider 工厂只依赖该快照。
/// </summary>
public sealed record AiModelConfigSnapshot(
    Guid Id,
    string Name,
    string ProviderKey,
    string BaseUrl,
    string Model,
    string? ApiKeyEnvVar,
    string? ApiKeyCiphertext,
    double? Temperature,
    int? MaxTokens,
    ThinkingMode ThinkingMode,
    ReasoningEffort? ReasoningEffort,
    bool SupportsTools,
    bool Enabled);
