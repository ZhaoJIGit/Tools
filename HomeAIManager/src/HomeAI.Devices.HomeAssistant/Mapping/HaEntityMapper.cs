using System.Globalization;
using System.Text.Json;
using HomeAI.Devices.HomeAssistant.Protocol;
using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;

namespace HomeAI.Devices.HomeAssistant.Mapping;

/// <summary>
/// HA 实体 ↔ 统一设备/能力模型。映射只依赖域名与属性，不发起网络请求。
/// </summary>
public sealed class HaEntityMapper
{
    public bool TryMap(HaStateDto state, out DeviceDescriptor descriptor)
    {
        descriptor = null!;

        var domain = HaEntityId.GetDomain(state.EntityId);
        if (domain is null)
        {
            return false;
        }

        var deviceType = MapDeviceType(domain);
        if (deviceType is null)
        {
            return false;
        }

        var capabilities = BuildCapabilities(domain, state);
        if (capabilities.Count == 0)
        {
            return false;
        }

        descriptor = new DeviceDescriptor(
            state.EntityId,
            GetFriendlyName(state),
            deviceType.Value,
            Brand: null,
            capabilities,
            BuildAttributes(domain, state));

        return true;
    }

    public bool TryMapState(HaStateDto state, out AdapterStateSnapshot snapshot)
    {
        snapshot = null!;

        var domain = HaEntityId.GetDomain(state.EntityId);
        if (domain is null || MapDeviceType(domain) is null)
        {
            return false;
        }

        var online = !IsUnavailable(state.State);
        var values = online ? BuildValues(domain, state) : new Dictionary<Capability, object?>();

        snapshot = new AdapterStateSnapshot(
            state.EntityId,
            online,
            values,
            state.LastUpdated ?? state.LastChanged,
            state.State);

        return true;
    }

    private static DeviceType? MapDeviceType(string domain) => domain switch
    {
        "light" => DeviceType.Light,
        "switch" => DeviceType.Outlet,
        "fan" => DeviceType.Outlet,
        "climate" => DeviceType.Climate,
        "cover" => DeviceType.Cover,
        "media_player" => DeviceType.MediaPlayer,
        "lock" => DeviceType.Lock,
        "sensor" => DeviceType.Sensor,
        "binary_sensor" => DeviceType.Sensor,
        _ => null
    };

    private static List<DeviceCapability> BuildCapabilities(string domain, HaStateDto state)
    {
        var capabilities = new List<DeviceCapability>();

        switch (domain)
        {
            case "light":
                capabilities.Add(Power());
                capabilities.Add(new(Capability.Brightness, true, CapabilityValueKind.Integer, 1, 100, "%"));
                if (HasColorMode(state, "color_temp", "color_temp_kelvin"))
                {
                    capabilities.Add(new(Capability.ColorTemperature, true, CapabilityValueKind.Integer, 2200, 6500, "K"));
                }

                if (HasColorMode(state, "hs", "rgb", "rgbw", "rgbww", "xy"))
                {
                    capabilities.Add(new(Capability.Color, true, CapabilityValueKind.Object));
                }

                break;

            case "switch":
                capabilities.Add(Power());
                break;

            case "fan":
                capabilities.Add(Power());
                capabilities.Add(FanMode());
                break;

            case "climate":
                capabilities.Add(Power());
                capabilities.Add(new(Capability.TargetTemperature, true, CapabilityValueKind.Number, 16, 32, "°C"));
                capabilities.Add(new(Capability.HvacMode, true, CapabilityValueKind.String,
                    AllowedValues: ["off", "heat", "cool", "auto", "dry", "fan_only"]));
                capabilities.Add(FanMode());
                capabilities.Add(new(Capability.CurrentTemperature, false, CapabilityValueKind.Number, -20, 60, "°C"));
                break;

            case "cover":
                capabilities.Add(Power());
                capabilities.Add(new(Capability.Position, true, CapabilityValueKind.Integer, 0, 100, "%"));
                break;

            case "media_player":
                capabilities.Add(new(Capability.Playback, true, CapabilityValueKind.String,
                    AllowedValues: ["playing", "paused", "stopped", "idle"]));
                capabilities.Add(new(Capability.Volume, true, CapabilityValueKind.Integer, 0, 100, "%"));
                break;

            case "lock":
                capabilities.Add(new(Capability.LockState, true, CapabilityValueKind.String,
                    AllowedValues: ["locked", "unlocked"]));
                break;

            case "sensor":
                var sensorCapability = MapSensorCapability(state);
                if (sensorCapability is not null)
                {
                    capabilities.Add(sensorCapability);
                }

                break;

            case "binary_sensor":
                var binaryCapability = MapBinarySensorCapability(state);
                if (binaryCapability is not null)
                {
                    capabilities.Add(binaryCapability);
                }

                break;
        }

        return capabilities;
    }

    private static Dictionary<Capability, object?> BuildValues(string domain, HaStateDto state)
    {
        var values = new Dictionary<Capability, object?>();

        switch (domain)
        {
            case "light":
                values[Capability.Power] = state.State;
                if (TryGetNumber(state, "brightness", out var brightness))
                {
                    values[Capability.Brightness] = Math.Clamp((int)Math.Round(brightness / 255.0 * 100), 1, 100);
                }

                if (TryGetNumber(state, "color_temp_kelvin", out var kelvin))
                {
                    values[Capability.ColorTemperature] = (int)Math.Round(kelvin);
                }

                if (TryGetHsColor(state, out var color))
                {
                    values[Capability.Color] = color;
                }

                break;

            case "switch":
                values[Capability.Power] = state.State;
                break;

            case "fan":
                values[Capability.Power] = state.State;
                if (TryGetNumber(state, "percentage", out var percentage))
                {
                    values[Capability.FanMode] = MapFanPercentage(percentage);
                }

                break;

            case "climate":
                values[Capability.Power] = state.State == "off" ? "off" : "on";
                values[Capability.HvacMode] = state.State;
                if (TryGetNumber(state, "temperature", out var target))
                {
                    values[Capability.TargetTemperature] = Math.Round(target, 1);
                }

                if (TryGetNumber(state, "current_temperature", out var current))
                {
                    values[Capability.CurrentTemperature] = Math.Round(current, 1);
                }

                if (TryGetString(state, "fan_mode", out var fanMode))
                {
                    values[Capability.FanMode] = fanMode;
                }

                break;

            case "cover":
                if (state.State is "open" or "opening")
                {
                    values[Capability.Power] = "on";
                }
                else if (state.State is "closed" or "closing")
                {
                    values[Capability.Power] = "off";
                }

                if (TryGetNumber(state, "current_position", out var position))
                {
                    values[Capability.Position] = Math.Clamp((int)Math.Round(position), 0, 100);
                }

                break;

            case "media_player":
                values[Capability.Playback] = state.State;
                if (TryGetNumber(state, "volume_level", out var volume))
                {
                    values[Capability.Volume] = Math.Clamp((int)Math.Round(volume * 100), 0, 100);
                }

                break;

            case "lock":
                values[Capability.LockState] = state.State;
                break;

            case "sensor":
                var sensorCapability = MapSensorCapability(state);
                if (sensorCapability is not null
                    && double.TryParse(state.State, NumberStyles.Float, CultureInfo.InvariantCulture, out var numeric))
                {
                    values[sensorCapability.Capability] = Math.Round(numeric, 2);
                }

                break;

            case "binary_sensor":
                var binaryCapability = MapBinarySensorCapability(state);
                if (binaryCapability is not null)
                {
                    values[binaryCapability.Capability] = binaryCapability.Capability == Capability.Presence
                        ? state.State == "on"
                        : state.State == "on" ? "open" : "closed";
                }

                break;
        }

        return values;
    }

    private static DeviceCapability Power()
        => new(Capability.Power, true, CapabilityValueKind.String, AllowedValues: ["on", "off"]);

    private static DeviceCapability FanMode()
        => new(Capability.FanMode, true, CapabilityValueKind.String,
            AllowedValues: ["auto", "low", "medium", "high"]);

    private static DeviceCapability? MapSensorCapability(HaStateDto state)
    {
        return GetString(state, "device_class") switch
        {
            "temperature" => new(Capability.Temperature, false, CapabilityValueKind.Number, -20, 60, "°C"),
            "humidity" => new(Capability.Humidity, false, CapabilityValueKind.Number, 0, 100, "%"),
            "illuminance" => new(Capability.Illuminance, false, CapabilityValueKind.Number, 0, 200000, "lx"),
            _ => GetString(state, "unit_of_measurement") switch
            {
                "%" => new(Capability.Humidity, false, CapabilityValueKind.Number, 0, 100, "%"),
                "°C" or "℃" => new(Capability.Temperature, false, CapabilityValueKind.Number, -20, 60, "°C"),
                "lx" => new(Capability.Illuminance, false, CapabilityValueKind.Number, 0, 200000, "lx"),
                _ => null
            }
        };
    }

    private static DeviceCapability? MapBinarySensorCapability(HaStateDto state)
    {
        return GetString(state, "device_class") switch
        {
            "motion" or "occupancy" or "presence"
                => new(Capability.Presence, false, CapabilityValueKind.Boolean),
            "door" or "window" or "opening" or "garage_door"
                => new(Capability.DoorState, false, CapabilityValueKind.String,
                    AllowedValues: ["open", "closed"]),
            _ => null
        };
    }

    private static bool HasColorMode(HaStateDto state, params string[] modes)
    {
        if (state.Attributes is null
            || !state.Attributes.TryGetValue("supported_color_modes", out var element)
            || element.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String
                && modes.Contains(item.GetString(), StringComparer.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryGetHsColor(HaStateDto state, out Dictionary<string, double> color)
    {
        color = null!;

        if (state.Attributes is null
            || !state.Attributes.TryGetValue("hs_color", out var element)
            || element.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var parts = element.EnumerateArray().ToList();
        if (parts.Count < 2
            || !TryConvertToDouble(parts[0], out var hue)
            || !TryConvertToDouble(parts[1], out var saturation))
        {
            return false;
        }

        color = new Dictionary<string, double>
        {
            ["h"] = Math.Round(hue, 1),
            ["s"] = Math.Round(saturation, 1)
        };

        return true;
    }

    private static bool TryGetNumber(HaStateDto state, string name, out double value)
    {
        value = 0;
        return state.Attributes is not null
            && state.Attributes.TryGetValue(name, out var element)
            && TryConvertToDouble(element, out value);
    }

    private static bool TryConvertToDouble(JsonElement element, out double value)
    {
        value = 0;

        return element.ValueKind switch
        {
            JsonValueKind.Number => element.TryGetDouble(out value),
            JsonValueKind.String => double.TryParse(
                element.GetString(),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out value),
            _ => false
        };
    }

    private static string? GetString(HaStateDto state, string name)
    {
        if (state.Attributes is null || !state.Attributes.TryGetValue(name, out var element))
        {
            return null;
        }

        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.GetRawText(),
            _ => null
        };
    }

    private static bool TryGetString(HaStateDto state, string name, out string value)
    {
        var text = GetString(state, name);
        value = text ?? string.Empty;
        return !string.IsNullOrEmpty(text);
    }

    private static string MapFanPercentage(double percentage) => percentage switch
    {
        <= 33 => "low",
        <= 66 => "medium",
        _ => "high"
    };

    private static bool IsUnavailable(string state)
        => state is "unavailable" or "unknown";

    private static string GetFriendlyName(HaStateDto state)
        => GetString(state, "friendly_name") ?? state.EntityId;

    private static Dictionary<string, string> BuildAttributes(string domain, HaStateDto state)
    {
        var attributes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["domain"] = domain,
            ["entity_id"] = state.EntityId
        };

        Add("friendly_name");
        Add("device_class");
        Add("unit_of_measurement");
        Add("supported_features");
        Add("supported_color_modes");

        return attributes;

        void Add(string key)
        {
            var value = GetString(state, key);
            if (!string.IsNullOrWhiteSpace(value))
            {
                attributes[key] = value;
            }
        }
    }
}
