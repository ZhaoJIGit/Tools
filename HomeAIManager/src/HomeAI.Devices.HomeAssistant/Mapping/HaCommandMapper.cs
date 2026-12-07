using System.Globalization;
using System.Text.Json;
using HomeAI.Devices.HomeAssistant.Protocol;
using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;

namespace HomeAI.Devices.HomeAssistant.Mapping;

/// <summary>
/// 统一能力命令 → HA 服务调用。业务层不出现 HA 服务名。
/// </summary>
public sealed class HaCommandMapper
{
    public bool TryMap(AdapterCommand command, out HaServiceCall call, out string? error)
    {
        call = null!;
        error = null;

        var domain = HaEntityId.GetDomain(command.ExternalId);
        if (domain is null)
        {
            error = $"无效的实体 ID：{command.ExternalId}";
            return false;
        }

        var action = command.Action.Trim().ToLowerInvariant();
        var data = new Dictionary<string, object?>(StringComparer.Ordinal);

        switch (command.Capability)
        {
            case Capability.Power:
            {
                var service = ResolvePowerService(domain, action, out error);
                if (service is null)
                {
                    return false;
                }

                call = new HaServiceCall(command.ExternalId, domain, service, data);
                return true;
            }

            case Capability.Brightness:
            {
                if (domain != "light")
                {
                    error = "只有 light 实体支持亮度";
                    return false;
                }

                if (!TryGetNumber(command.Parameters, out var brightness, "value", "brightness", "brightness_pct"))
                {
                    error = "缺少亮度参数 value（1–100）";
                    return false;
                }

                data["brightness_pct"] = Math.Clamp(brightness, 1, 100);
                call = new HaServiceCall(command.ExternalId, domain, "turn_on", data);
                return true;
            }

            case Capability.ColorTemperature:
            {
                if (domain != "light")
                {
                    error = "只有 light 实体支持色温";
                    return false;
                }

                if (!TryGetNumber(command.Parameters, out var kelvin, "value", "kelvin", "color_temp_kelvin"))
                {
                    error = "缺少色温参数 value（K）";
                    return false;
                }

                data["color_temp_kelvin"] = Math.Round(kelvin);
                call = new HaServiceCall(command.ExternalId, domain, "turn_on", data);
                return true;
            }

            case Capability.Color:
            {
                if (domain != "light")
                {
                    error = "只有 light 实体支持颜色";
                    return false;
                }

                if (!TryGetHsColor(command.Parameters, out var hue, out var saturation))
                {
                    error = "缺少颜色参数 h/s";
                    return false;
                }

                data["hs_color"] = new[] { hue, saturation };
                call = new HaServiceCall(command.ExternalId, domain, "turn_on", data);
                return true;
            }

            case Capability.TargetTemperature:
            {
                if (domain != "climate")
                {
                    error = "只有 climate 实体支持目标温度";
                    return false;
                }

                if (!TryGetNumber(command.Parameters, out var temperature, "value", "temperature"))
                {
                    error = "缺少目标温度参数 value";
                    return false;
                }

                data["temperature"] = temperature;
                call = new HaServiceCall(command.ExternalId, domain, "set_temperature", data);
                return true;
            }

            case Capability.HvacMode:
            {
                if (domain != "climate")
                {
                    error = "只有 climate 实体支持运行模式";
                    return false;
                }

                var mode = GetString(command.Parameters, "value", "mode", "hvac_mode") ?? action;
                if (mode is not ("off" or "heat" or "cool" or "auto" or "dry" or "fan_only"))
                {
                    error = $"不支持的运行模式：{mode}";
                    return false;
                }

                data["hvac_mode"] = mode;
                call = new HaServiceCall(command.ExternalId, domain, "set_hvac_mode", data);
                return true;
            }

            case Capability.FanMode:
            {
                var mode = GetString(command.Parameters, "value", "mode", "fan_mode") ?? action;

                if (domain == "climate")
                {
                    data["fan_mode"] = mode;
                    call = new HaServiceCall(command.ExternalId, domain, "set_fan_mode", data);
                    return true;
                }

                if (domain == "fan")
                {
                    if (!TryMapFanModeToPercentage(mode, out var percentage))
                    {
                        error = $"不支持的 fan 模式：{mode}";
                        return false;
                    }

                    data["percentage"] = percentage;
                    call = new HaServiceCall(command.ExternalId, domain, "set_percentage", data);
                    return true;
                }

                error = "只有 climate/fan 实体支持风速";
                return false;
            }

            case Capability.Position:
            {
                if (domain != "cover")
                {
                    error = "只有 cover 实体支持位置";
                    return false;
                }

                if (!TryGetNumber(command.Parameters, out var position, "value", "position"))
                {
                    error = "缺少位置参数 value（0–100）";
                    return false;
                }

                data["position"] = Math.Clamp((int)Math.Round(position), 0, 100);
                call = new HaServiceCall(command.ExternalId, domain, "set_cover_position", data);
                return true;
            }

            case Capability.Volume:
            {
                if (domain != "media_player")
                {
                    error = "只有 media_player 实体支持音量";
                    return false;
                }

                if (!TryGetNumber(command.Parameters, out var volume, "value", "volume"))
                {
                    error = "缺少音量参数 value（0–100）";
                    return false;
                }

                data["volume_level"] = Math.Clamp(volume, 0, 100) / 100.0;
                call = new HaServiceCall(command.ExternalId, domain, "volume_set", data);
                return true;
            }

            case Capability.Playback:
            {
                if (domain != "media_player")
                {
                    error = "只有 media_player 实体支持播放控制";
                    return false;
                }

                var playback = GetString(command.Parameters, "value", "action") ?? action;
                var service = playback switch
                {
                    "play" or "playing" => "media_play",
                    "pause" or "paused" => "media_pause",
                    "stop" or "stopped" => "media_stop",
                    _ => null
                };

                if (service is null)
                {
                    error = $"不支持的播放动作：{playback}";
                    return false;
                }

                call = new HaServiceCall(command.ExternalId, domain, service, data);
                return true;
            }

            case Capability.LockState:
            {
                if (domain != "lock")
                {
                    error = "只有 lock 实体支持锁定状态";
                    return false;
                }

                var state = GetString(command.Parameters, "value", "state") ?? action;
                var service = state switch
                {
                    "lock" or "locked" => "lock",
                    "unlock" or "unlocked" => "unlock",
                    _ => null
                };

                if (service is null)
                {
                    error = $"不支持的锁动作：{state}";
                    return false;
                }

                call = new HaServiceCall(command.ExternalId, domain, service, data);
                return true;
            }

            default:
                error = $"HA 适配器不支持能力：{command.Capability}";
                return false;
        }
    }

    private static string? ResolvePowerService(string domain, string action, out string? error)
    {
        error = null;

        var turnOn = action is "on" or "open" or "turn_on";
        var turnOff = action is "off" or "close" or "turn_off";
        if (!turnOn && !turnOff)
        {
            error = $"Power 动作必须为 on/off，收到：{action}";
            return null;
        }

        if (domain == "cover")
        {
            return turnOn ? "open_cover" : "close_cover";
        }

        if (domain is "light" or "switch" or "fan" or "media_player" or "climate" or "input_boolean")
        {
            return turnOn ? "turn_on" : "turn_off";
        }

        error = $"domain {domain} 不支持 Power";
        return null;
    }

    private static bool TryGetNumber(
        IReadOnlyDictionary<string, object?> parameters,
        out double value,
        params string[] names)
    {
        foreach (var name in names)
        {
            if (!parameters.TryGetValue(name, out var raw) || raw is null)
            {
                continue;
            }

            if (raw is JsonElement element)
            {
                if (element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out value))
                {
                    return true;
                }

                if (element.ValueKind == JsonValueKind.String
                    && double.TryParse(element.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                {
                    return true;
                }
            }
            else
            {
                try
                {
                    value = Convert.ToDouble(raw, CultureInfo.InvariantCulture);
                    return true;
                }
                catch (FormatException)
                {
                }
                catch (InvalidCastException)
                {
                }
            }
        }

        value = 0;
        return false;
    }

    private static string? GetString(IReadOnlyDictionary<string, object?> parameters, params string[] names)
    {
        foreach (var name in names)
        {
            if (!parameters.TryGetValue(name, out var raw) || raw is null)
            {
                continue;
            }

            if (raw is string text)
            {
                return text;
            }

            if (raw is JsonElement element && element.ValueKind == JsonValueKind.String)
            {
                return element.GetString();
            }
        }

        return null;
    }

    private static bool TryGetHsColor(
        IReadOnlyDictionary<string, object?> parameters,
        out double hue,
        out double saturation)
    {
        hue = 0;
        saturation = 0;

        if (TryGetNumber(parameters, out hue, "h", "hue")
            && TryGetNumber(parameters, out saturation, "s", "saturation"))
        {
            return true;
        }

        if (parameters.TryGetValue("hs_color", out var raw) && raw is JsonElement element
            && element.ValueKind == JsonValueKind.Array)
        {
            var parts = element.EnumerateArray().ToList();
            if (parts.Count >= 2
                && parts[0].ValueKind == JsonValueKind.Number
                && parts[1].ValueKind == JsonValueKind.Number)
            {
                hue = parts[0].GetDouble();
                saturation = parts[1].GetDouble();
                return true;
            }
        }

        return false;
    }

    private static bool TryMapFanModeToPercentage(string mode, out int percentage)
    {
        percentage = mode switch
        {
            "low" => 33,
            "medium" => 66,
            "high" => 100,
            _ => -1
        };

        return percentage >= 0;
    }
}
