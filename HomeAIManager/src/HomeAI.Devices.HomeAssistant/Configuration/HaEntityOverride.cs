namespace HomeAI.Devices.HomeAssistant.Configuration;

public sealed class HaEntityOverride
{
    public string? Room { get; set; }

    public bool Hidden { get; set; }

    public string? DeviceType { get; set; }
}
