using System.Globalization;
using System.Text.Json;
using HomeAI.Devices.Capabilities;
using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;
using HomeAI.Shared.Results;

namespace HomeAI.Devices.Capabilities;

public sealed record CapabilityValidationResult(
    bool IsValid,
    string? ErrorCode = null,
    string? Message = null,
    IReadOnlyDictionary<string, string>? FieldErrors = null)
{
    public static CapabilityValidationResult Ok() => new(true);

    public static CapabilityValidationResult Fail(string errorCode, string message, string? field = null)
        => new(
            false,
            errorCode,
            message,
            field is null
                ? null
                : new Dictionary<string, string> { [field] = message });
}

public interface ICapabilityValidator
{
    CapabilityValidationResult Validate(
        DeviceDescriptor device,
        Capability capability,
        string action,
        IReadOnlyDictionary<string, object?> parameters);
}

/// <summary>
/// 在命令进入适配器之前校验能力、动作、参数类型与范围。
/// </summary>
public sealed class CapabilityValidator : ICapabilityValidator
{
    private static readonly Dictionary<Capability, string[]> ValueKeys = new()
    {
        [Capability.Power] = ["value"],
        [Capability.Brightness] = ["value", "brightness", "brightness_pct"],
        [Capability.ColorTemperature] = ["value", "kelvin", "color_temp_kelvin"],
        [Capability.Color] = ["value", "h", "hue", "s", "saturation", "v", "hs_color"],
        [Capability.TargetTemperature] = ["value", "temperature"],
        [Capability.HvacMode] = ["value", "mode", "hvac_mode"],
        [Capability.FanMode] = ["value", "mode", "fan_mode"],
        [Capability.Position] = ["value", "position"],
        [Capability.Volume] = ["value", "volume"],
        [Capability.Playback] = ["value", "action"],
        [Capability.LockState] = ["value", "state"]
    };

    private readonly CapabilityCatalog _catalog;

    public CapabilityValidator(CapabilityCatalog catalog)
    {
        _catalog = catalog;
    }

    public CapabilityValidationResult Validate(
        DeviceDescriptor device,
        Capability capability,
        string action,
        IReadOnlyDictionary<string, object?> parameters)
    {
        if (!_catalog.TryGet(capability, out var definition))
        {
            return CapabilityValidationResult.Fail(
                ErrorCodes.DeviceCapabilityUnsupported,
                $"未定义的能力：{capability}");
        }

        if (!definition.ApplicableDeviceTypes.Contains(device.DeviceType))
        {
            return CapabilityValidationResult.Fail(
                ErrorCodes.DeviceCapabilityUnsupported,
                $"设备类型 {device.DeviceType} 不支持能力 {capability}");
        }

        var deviceCapability = device.Capabilities
            .FirstOrDefault(item => item.Capability == capability);

        if (deviceCapability is null)
        {
            return CapabilityValidationResult.Fail(
                ErrorCodes.DeviceCapabilityUnsupported,
                $"设备「{device.Name}」未声明能力 {capability}");
        }

        if (!definition.Writable || !deviceCapability.Writable)
        {
            return CapabilityValidationResult.Fail(
                ErrorCodes.DeviceCapabilityReadOnly,
                $"能力 {capability} 为只读，不能写入");
        }

        var normalizedAction = action.Trim().ToLowerInvariant();
        if (!CapabilityCatalog.IsActionSupported(capability, normalizedAction))
        {
            return CapabilityValidationResult.Fail(
                ErrorCodes.DeviceCommandInvalid,
                $"能力 {capability} 不支持动作 {action}");
        }

        var allowedKeys = ValueKeys[capability];
        var unknownKeys = parameters.Keys
            .Where(key => !allowedKeys.Contains(key, StringComparer.OrdinalIgnoreCase))
            .ToList();

        if (unknownKeys.Count > 0)
        {
            return CapabilityValidationResult.Fail(
                ErrorCodes.DeviceCommandInvalid,
                $"不支持的参数：{string.Join(", ", unknownKeys)}");
        }

        if (capability == Capability.Color)
        {
            return ValidateColor(parameters);
        }

        if (capability is Capability.Power or Capability.Playback or Capability.LockState
            && normalizedAction != "set"
            && !parameters.ContainsKey("value"))
        {
            return CapabilityValidationResult.Ok();
        }

        if (!TryGetValue(parameters, allowedKeys, out var rawValue))
        {
            return CapabilityValidationResult.Fail(
                ErrorCodes.DeviceCommandInvalid,
                $"能力 {capability} 缺少参数 value",
                "value");
        }

        return definition.ValueKind switch
        {
            CapabilityValueKind.Boolean => ValidateBoolean(capability, rawValue),
            CapabilityValueKind.Integer => ValidateNumber(capability, rawValue, definition, integer: true),
            CapabilityValueKind.Number => ValidateNumber(capability, rawValue, definition, integer: false),
            CapabilityValueKind.String => ValidateString(capability, rawValue, definition),
            _ => CapabilityValidationResult.Ok()
        };
    }

    private static CapabilityValidationResult ValidateBoolean(Capability capability, object? rawValue)
    {
        if (rawValue is bool)
        {
            return CapabilityValidationResult.Ok();
        }

        if (rawValue is JsonElement element && element.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return CapabilityValidationResult.Ok();
        }

        return CapabilityValidationResult.Fail(
            ErrorCodes.DeviceCommandInvalid,
            $"能力 {capability} 需要布尔值",
            "value");
    }

    private static CapabilityValidationResult ValidateNumber(
        Capability capability,
        object? rawValue,
        CapabilityDefinition definition,
        bool integer)
    {
        if (!TryConvertToDouble(rawValue, out var value))
        {
            return CapabilityValidationResult.Fail(
                ErrorCodes.DeviceCommandInvalid,
                $"能力 {capability} 需要数值",
                "value");
        }

        if (integer && Math.Abs(value - Math.Round(value)) > 0.0001)
        {
            return CapabilityValidationResult.Fail(
                ErrorCodes.DeviceCommandInvalid,
                $"能力 {capability} 需要整数",
                "value");
        }

        if (definition.Min is { } min && value < min)
        {
            return CapabilityValidationResult.Fail(
                ErrorCodes.DeviceCommandInvalid,
                $"能力 {capability} 不能小于 {min}{definition.Unit}",
                "value");
        }

        if (definition.Max is { } max && value > max)
        {
            return CapabilityValidationResult.Fail(
                ErrorCodes.DeviceCommandInvalid,
                $"能力 {capability} 不能大于 {max}{definition.Unit}",
                "value");
        }

        return CapabilityValidationResult.Ok();
    }

    private static CapabilityValidationResult ValidateString(
        Capability capability,
        object? rawValue,
        CapabilityDefinition definition)
    {
        if (!TryGetString(rawValue, out var text))
        {
            return CapabilityValidationResult.Fail(
                ErrorCodes.DeviceCommandInvalid,
                $"能力 {capability} 需要字符串值",
                "value");
        }

        var normalized = text.Trim().ToLowerInvariant();

        if (definition.AllowedValues is { Count: > 0 }
            && !definition.AllowedValues.Contains(normalized, StringComparer.OrdinalIgnoreCase))
        {
            return CapabilityValidationResult.Fail(
                ErrorCodes.DeviceCommandInvalid,
                $"能力 {capability} 不允许值 {text}，可选：{string.Join("/", definition.AllowedValues)}",
                "value");
        }

        return CapabilityValidationResult.Ok();
    }

    private static CapabilityValidationResult ValidateColor(IReadOnlyDictionary<string, object?> parameters)
    {
        if (!TryGetHsColor(parameters, out var hue, out var saturation))
        {
            return CapabilityValidationResult.Fail(
                ErrorCodes.DeviceCommandInvalid,
                "颜色需要 h/s（或 value 对象）",
                "value");
        }

        if (hue is < 0 or > 360)
        {
            return CapabilityValidationResult.Fail(
                ErrorCodes.DeviceCommandInvalid,
                "色相 h 必须在 0–360 之间",
                "h");
        }

        if (saturation is < 0 or > 100)
        {
            return CapabilityValidationResult.Fail(
                ErrorCodes.DeviceCommandInvalid,
                "饱和度 s 必须在 0–100 之间",
                "s");
        }

        return CapabilityValidationResult.Ok();
    }

    private static bool TryGetValue(
        IReadOnlyDictionary<string, object?> parameters,
        IEnumerable<string> keys,
        out object? value)
    {
        foreach (var key in keys)
        {
            if (parameters.TryGetValue(key, out value))
            {
                return true;
            }
        }

        value = null;
        return false;
    }

    private static bool TryConvertToDouble(object? rawValue, out double value)
    {
        value = 0;

        switch (rawValue)
        {
            case null:
                return false;

            case JsonElement element when element.ValueKind == JsonValueKind.Number:
                return element.TryGetDouble(out value);

            case JsonElement element when element.ValueKind == JsonValueKind.String:
                return double.TryParse(
                    element.GetString(),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out value);

            case string text:
                return double.TryParse(
                    text,
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out value);

            default:
                try
                {
                    value = Convert.ToDouble(rawValue, CultureInfo.InvariantCulture);
                    return true;
                }
                catch (FormatException)
                {
                    return false;
                }
                catch (InvalidCastException)
                {
                    return false;
                }
        }
    }

    private static bool TryGetString(object? rawValue, out string value)
    {
        value = string.Empty;

        switch (rawValue)
        {
            case null:
                return false;

            case string text:
                value = text;
                return true;

            case JsonElement element when element.ValueKind == JsonValueKind.String:
                value = element.GetString() ?? string.Empty;
                return true;

            default:
                value = Convert.ToString(rawValue, CultureInfo.InvariantCulture) ?? string.Empty;
                return value.Length > 0;
        }
    }

    private static bool TryGetHsColor(
        IReadOnlyDictionary<string, object?> parameters,
        out double hue,
        out double saturation)
    {
        hue = 0;
        saturation = 0;

        if (TryGetValue(parameters, ["h", "hue"], out var hueValue)
            && TryGetValue(parameters, ["s", "saturation"], out var saturationValue)
            && TryConvertToDouble(hueValue, out hue)
            && TryConvertToDouble(saturationValue, out saturation))
        {
            return true;
        }

        if (parameters.TryGetValue("hs_color", out var hsColor)
            && hsColor is JsonElement hsElement
            && hsElement.ValueKind == JsonValueKind.Array)
        {
            var hsParts = hsElement.EnumerateArray().ToList();
            if (hsParts.Count >= 2
                && TryConvertToDouble(hsParts[0], out hue)
                && TryConvertToDouble(hsParts[1], out saturation))
            {
                return true;
            }
        }

        if (!parameters.TryGetValue("value", out var rawValue))
        {
            return false;
        }

        if (rawValue is JsonElement element && element.ValueKind == JsonValueKind.Object)
        {
            return TryReadColorObject(
                element.TryGetProperty("h", out var h) ? h : default,
                element.TryGetProperty("s", out var s) ? s : default,
                out hue,
                out saturation);
        }

        if (rawValue is JsonElement array && array.ValueKind == JsonValueKind.Array)
        {
            var parts = array.EnumerateArray().ToList();
            if (parts.Count >= 2 && TryConvertToDouble(parts[0], out hue)
                && TryConvertToDouble(parts[1], out saturation))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryReadColorObject(
        JsonElement hueElement,
        JsonElement saturationElement,
        out double hue,
        out double saturation)
    {
        hue = 0;
        saturation = 0;

        return TryConvertToDouble(hueElement, out hue)
            && TryConvertToDouble(saturationElement, out saturation);
    }
}
