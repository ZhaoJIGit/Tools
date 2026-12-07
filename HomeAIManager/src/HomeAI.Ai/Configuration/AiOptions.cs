namespace HomeAI.Ai.Configuration;

public sealed class AiOptions
{
    public const string SectionName = "Ai";

    public int RequestTimeoutSeconds { get; set; } = 60;

    public int MaxRetries { get; set; } = 2;
}
