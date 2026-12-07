namespace HomeAI.Domain.Enums;

public enum MemberRole
{
    Owner,
    Member,
    Guest
}

public enum PreferenceSource
{
    Explicit,
    Inferred
}

public enum AiThinkingMode
{
    Disabled,
    Enabled,
    Auto
}
