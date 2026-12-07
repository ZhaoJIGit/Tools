using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;

namespace HomeAI.Devices.Capabilities;

public sealed record CapabilityDefinition(
    Capability Capability,
    CapabilityValueKind ValueKind,
    bool Writable,
    IReadOnlySet<DeviceType> ApplicableDeviceTypes,
    double? Min = null,
    double? Max = null,
    string? Unit = null,
    IReadOnlyList<string>? AllowedValues = null,
    bool RequiresConfirmation = false);

/// <summary>
/// 能力目录是设备参数、类型兼容性与安全边界的唯一事实来源。
/// </summary>
public sealed class CapabilityCatalog
{
    public static CapabilityCatalog Default { get; } = new();

    private readonly IReadOnlyDictionary<Capability, CapabilityDefinition> _definitions;

    private CapabilityCatalog()
    {
        _definitions = BuildDefinitions();
    }

    public IReadOnlyCollection<CapabilityDefinition> All => _definitions.Values.ToList();

    public bool TryGet(Capability capability, out CapabilityDefinition definition)
        => _definitions.TryGetValue(capability, out definition!);

    public CapabilityDefinition Get(Capability capability)
        => _definitions.TryGetValue(capability, out var definition)
            ? definition
            : throw new KeyNotFoundException($"未定义能力：{capability}");

    public bool IsSupported(DeviceType deviceType, Capability capability)
        => _definitions.TryGetValue(capability, out var definition)
            && definition.ApplicableDeviceTypes.Contains(deviceType);

    /// <summary>
    /// 生成设备类型的能力描述，供适配器发现、UI 渲染与工具读取。
    /// </summary>
    public IReadOnlyList<DeviceCapability> Describe(DeviceType deviceType)
    {
        return _definitions.Values
            .Where(definition => definition.ApplicableDeviceTypes.Contains(deviceType))
            .OrderBy(definition => definition.Capability)
            .Select(definition => new DeviceCapability(
                definition.Capability,
                definition.Writable,
                definition.ValueKind,
                definition.Min,
                definition.Max,
                definition.Unit,
                definition.AllowedValues))
            .ToList();
    }

    public static bool IsActionSupported(Capability capability, string action)
    {
        var normalized = action.Trim().ToLowerInvariant();

        return capability switch
        {
            Capability.Power => normalized is "on" or "off" or "turn_on" or "turn_off" or "open" or "close",
            Capability.Playback => normalized is "set" or "play" or "pause" or "stop"
                or "playing" or "paused" or "stopped",
            Capability.LockState => normalized is "set" or "lock" or "unlock"
                or "locked" or "unlocked",
            _ => normalized == "set"
        };
    }

    private static IReadOnlyDictionary<Capability, CapabilityDefinition> BuildDefinitions()
    {
        var definitions = new[]
        {
            Define(
                Capability.Power,
                CapabilityValueKind.String,
                writable: true,
                [DeviceType.Light, DeviceType.Outlet, DeviceType.Climate, DeviceType.Cover,
                    DeviceType.MediaPlayer, DeviceType.Tv, DeviceType.Hood, DeviceType.Stove,
                    DeviceType.BathHeater],
                allowedValues: ["on", "off"]),

            Define(
                Capability.Brightness,
                CapabilityValueKind.Integer,
                writable: true,
                [DeviceType.Light],
                min: 1, max: 100, unit: "%"),

            Define(
                Capability.ColorTemperature,
                CapabilityValueKind.Integer,
                writable: true,
                [DeviceType.Light],
                min: 2200, max: 6500, unit: "K"),

            Define(
                Capability.Color,
                CapabilityValueKind.Object,
                writable: true,
                [DeviceType.Light]),

            Define(
                Capability.TargetTemperature,
                CapabilityValueKind.Number,
                writable: true,
                [DeviceType.Climate, DeviceType.BathHeater],
                min: 16, max: 32, unit: "°C"),

            Define(
                Capability.CurrentTemperature,
                CapabilityValueKind.Number,
                writable: false,
                [DeviceType.Climate],
                min: -20, max: 60, unit: "°C"),

            Define(
                Capability.HvacMode,
                CapabilityValueKind.String,
                writable: true,
                [DeviceType.Climate],
                allowedValues: ["off", "heat", "cool", "auto", "dry", "fan_only"]),

            Define(
                Capability.FanMode,
                CapabilityValueKind.String,
                writable: true,
                [DeviceType.Climate, DeviceType.Hood, DeviceType.BathHeater],
                allowedValues: ["auto", "low", "medium", "high"]),

            Define(
                Capability.Position,
                CapabilityValueKind.Integer,
                writable: true,
                [DeviceType.Cover],
                min: 0, max: 100, unit: "%"),

            Define(
                Capability.Volume,
                CapabilityValueKind.Integer,
                writable: true,
                [DeviceType.MediaPlayer, DeviceType.Tv],
                min: 0, max: 100, unit: "%"),

            Define(
                Capability.Playback,
                CapabilityValueKind.String,
                writable: true,
                [DeviceType.MediaPlayer, DeviceType.Tv],
                allowedValues: ["playing", "paused", "stopped", "idle"]),

            Define(
                Capability.LockState,
                CapabilityValueKind.String,
                writable: true,
                [DeviceType.Lock],
                allowedValues: ["locked", "unlocked"],
                requiresConfirmation: true),

            Define(
                Capability.Presence,
                CapabilityValueKind.Boolean,
                writable: false,
                [DeviceType.Radar]),

            Define(
                Capability.Illuminance,
                CapabilityValueKind.Number,
                writable: false,
                [DeviceType.Sensor],
                min: 0, max: 200_000, unit: "lx"),

            Define(
                Capability.Temperature,
                CapabilityValueKind.Number,
                writable: false,
                [DeviceType.Sensor],
                min: -20, max: 60, unit: "°C"),

            Define(
                Capability.Humidity,
                CapabilityValueKind.Number,
                writable: false,
                [DeviceType.Sensor],
                min: 0, max: 100, unit: "%"),

            Define(
                Capability.DoorState,
                CapabilityValueKind.String,
                writable: false,
                [DeviceType.Sensor],
                allowedValues: ["open", "closed"]),

            Define(
                Capability.Alarm,
                CapabilityValueKind.String,
                writable: false,
                [DeviceType.Sensor],
                allowedValues: ["none", "smoke", "gas", "water"]),

            Define(
                Capability.Battery,
                CapabilityValueKind.Integer,
                writable: false,
                [DeviceType.Lock, DeviceType.Sensor],
                min: 0, max: 100, unit: "%")
        };

        return definitions.ToDictionary(definition => definition.Capability);
    }

    private static CapabilityDefinition Define(
        Capability capability,
        CapabilityValueKind valueKind,
        bool writable,
        DeviceType[] applicableDeviceTypes,
        double? min = null,
        double? max = null,
        string? unit = null,
        string[]? allowedValues = null,
        bool requiresConfirmation = false)
    {
        return new CapabilityDefinition(
            capability,
            valueKind,
            writable,
            applicableDeviceTypes.ToHashSet(),
            min,
            max,
            unit,
            allowedValues,
            requiresConfirmation);
    }
}
