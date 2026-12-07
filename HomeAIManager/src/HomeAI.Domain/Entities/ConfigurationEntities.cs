using HomeAI.Domain.Enums;

namespace HomeAI.Domain.Entities;

public sealed class AiModelConfig : VersionedEntity
{
    public string Name { get; set; } = string.Empty;

    public string ProviderKey { get; set; } = string.Empty;

    public string BaseUrl { get; set; } = "https://api.deepseek.com";

    public string Model { get; set; } = string.Empty;

    /// <summary>推荐方式：只存环境变量名。</summary>
    public string? ApiKeyEnvVar { get; set; }

    /// <summary>可选：DataProtection 加密后的密钥；不得存明文。</summary>
    public string? ApiKeyCiphertext { get; set; }

    public double? Temperature { get; set; }

    public int? MaxTokens { get; set; }

    public AiThinkingMode ThinkingMode { get; set; } = AiThinkingMode.Disabled;

    public string? ReasoningEffort { get; set; }

    public bool SupportsTools { get; set; } = true;

    public bool IsDefault { get; set; }

    public bool Enabled { get; set; } = true;

    public string? ExtraParamsJson { get; set; }
}

public sealed class UserPreference : AuditableEntity
{
    public Guid HomeId { get; set; }

    public Home? Home { get; set; }

    public Guid? MemberId { get; set; }

    public string Key { get; set; } = string.Empty;

    public string ValueJson { get; set; } = "null";

    public PreferenceSource Source { get; set; } = PreferenceSource.Explicit;

    public double? Confidence { get; set; }
}

public sealed class MemoryFact : EntityBase
{
    public Guid HomeId { get; set; }

    public Home? Home { get; set; }

    public Guid? MemberId { get; set; }

    public string Fact { get; set; } = string.Empty;

    public string? TagsJson { get; set; }

    public double Confidence { get; set; } = 1.0;

    public Guid? SourceConversationId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset LastUsedAt { get; set; }
}

public sealed class SystemSetting
{
    public string Key { get; set; } = string.Empty;

    public string ValueJson { get; set; } = "null";

    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class AuditEvent : EntityBase
{
    public Guid HomeId { get; set; }

    public Home? Home { get; set; }

    public string Category { get; set; } = string.Empty;

    public string Action { get; set; } = string.Empty;

    public string SubjectType { get; set; } = string.Empty;

    public Guid? SubjectId { get; set; }

    public ActorType ActorType { get; set; }

    public string? ActorId { get; set; }

    public string? DetailJson { get; set; }

    public string? CorrelationId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
