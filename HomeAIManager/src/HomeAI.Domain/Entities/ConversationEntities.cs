using HomeAI.Domain.Enums;

namespace HomeAI.Domain.Entities;

public sealed class Conversation : AuditableEntity
{
    public Guid HomeId { get; set; }

    public Home? Home { get; set; }

    public Guid? MemberId { get; set; }

    public string Title { get; set; } = string.Empty;

    public Guid? ModelConfigId { get; set; }

    public int MessageCount { get; set; }

    public string? Summary { get; set; }

    public int SummarizedThroughSeq { get; set; }

    public ICollection<ChatMessage> Messages { get; set; } = new List<ChatMessage>();
}

public sealed class ChatMessage : EntityBase
{
    public Guid ConversationId { get; set; }

    public Conversation? Conversation { get; set; }

    /// <summary>会话内自增序号，从 1 开始。</summary>
    public int Seq { get; set; }

    public ChatRole Role { get; set; }

    public string Content { get; set; } = string.Empty;

    /// <summary>思考内容仅用于审计展示，禁止回传给模型。</summary>
    public string? ReasoningContent { get; set; }

    public string? ToolCallsJson { get; set; }

    public string? ToolCallId { get; set; }

    public string? ModelName { get; set; }

    public int? PromptTokens { get; set; }

    public int? CompletionTokens { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class ToolInvocation : EntityBase
{
    public Guid? ConversationId { get; set; }

    public Guid? ChatMessageId { get; set; }

    public string ToolCallId { get; set; } = string.Empty;

    public string ToolName { get; set; } = string.Empty;

    public string ArgumentsJson { get; set; } = "{}";

    public string ResultJson { get; set; } = "{}";

    public ToolInvocationStatus Status { get; set; }

    public string? ErrorCode { get; set; }

    public int DurationMs { get; set; }

    public string? CorrelationId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
