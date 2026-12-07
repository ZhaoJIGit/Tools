namespace HomeAI.Devices.Virtual.Configuration;

public sealed class VirtualAdapterOptions
{
    public const string SectionName = "Adapters:Virtual";

    public bool Enabled { get; set; } = true;

    public bool SeedSampleHome { get; set; } = true;

    public int LatencyMs { get; set; } = 50;
}
