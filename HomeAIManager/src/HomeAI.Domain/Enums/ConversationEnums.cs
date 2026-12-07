namespace HomeAI.Domain.Enums;

public enum ChatRole
{
    System,
    User,
    Assistant,
    Tool
}

public enum ToolInvocationStatus
{
    Succeeded,
    Failed,
    Rejected,
    Timeout,
    Cancelled
}
