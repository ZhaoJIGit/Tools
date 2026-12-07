using System.Globalization;
using System.Text.Json;
using HomeAI.Devices.Abstractions;
using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;
using HomeAI.HomeState.Abstractions;

namespace HomeAI.Ai.Decision;

public enum SuggestionSeverity
{
    Info,
    Warning,
    Critical
}

public sealed record Suggestion(
    string Id,
    SuggestionSeverity Severity,
    string Category,
    string Title,
    string Reason,
    IReadOnlyList<string> Evidence,
    string Action);

/// <summary>
/// 确定性主动建议：只依赖家庭快照与设备状态，不需要模型在线。
/// </summary>
public static class SuggestionEngine
{
    public static IReadOnlyList<Suggestion> Evaluate(
        HomeSnapshot snapshot,
        IReadOnlyList<DeviceSummary> devices)
    {
        var suggestions = new List<Suggestion>();

        if (snapshot.Gas == HomeGasState.Alert)
        {
            suggestions.Add(new Suggestion(
                "gas_alert",
                SuggestionSeverity.Critical,
                "安全",
                "燃气告警",
                "燃气传感器上报告警，存在安全风险。",
                ["燃气状态：告警"],
                "立即开窗通风、关闭燃气阀门并检查设备；必要时联系物业。"));
        }

        if (snapshot.IsNight && snapshot.FrontDoorLock == HomeLockState.Unlocked)
        {
            suggestions.Add(new Suggestion(
                "night_unlock",
                SuggestionSeverity.Warning,
                "安全",
                "夜间门锁未上锁",
                "当前处于夜间，前门门锁状态为未上锁。",
                ["门锁状态：未上锁", "时间：夜间"],
                "确认访客情况后上锁；可执行「睡眠模式」统一检查。"));
        }

        if (snapshot.Occupancy == OccupancyState.Empty && snapshot.LightsOn > 0)
        {
            suggestions.Add(new Suggestion(
                "away_lights_on",
                SuggestionSeverity.Info,
                "节能",
                "离家仍有灯光开启",
                $"家中无人，但仍有 {snapshot.LightsOn} 盏灯处于开启状态。",
                [$"灯光：{snapshot.LightsOn}/{snapshot.LightsTotal} 开"],
                "可执行「离家模式」或关闭对应灯光。"));
        }

        if (snapshot.DevicesOnline < snapshot.DevicesTotal)
        {
            var offline = devices
                .Where(device => !device.Online)
                .Select(device => device.Name)
                .Take(5)
                .ToList();

            suggestions.Add(new Suggestion(
                "devices_offline",
                SuggestionSeverity.Warning,
                "可用性",
                "部分设备离线",
                $"共有 {snapshot.DevicesTotal - snapshot.DevicesOnline} 台设备离线。",
                offline.Count > 0 ? offline : ["离线设备信息不可用"],
                "检查设备网络、电源或适配器状态。"));
        }

        if (snapshot.Occupancy == OccupancyState.Empty)
        {
            var openDoors = devices
                .Where(device => IsOpen(device.Values.GetValueOrDefault(Capability.DoorState)))
                .Select(device => device.Name)
                .Take(5)
                .ToList();

            if (openDoors.Count > 0)
            {
                suggestions.Add(new Suggestion(
                    "door_open_away",
                    SuggestionSeverity.Warning,
                    "安全",
                    "离家时门窗未关闭",
                    $"家中无人，但有 {openDoors.Count} 个门窗传感器为开启状态。",
                    openDoors,
                    "确认现场情况后关闭门窗。"));
            }
        }

        var lowBattery = devices
            .Where(device => TryBattery(device.Values.GetValueOrDefault(Capability.Battery)) is { } battery && battery < 20)
            .Select(device => device.Name)
            .Take(5)
            .ToList();

        if (lowBattery.Count > 0)
        {
            suggestions.Add(new Suggestion(
                "battery_low",
                SuggestionSeverity.Info,
                "维护",
                "设备电量偏低",
                $"有 {lowBattery.Count} 台设备电量低于 20%。",
                lowBattery,
                "及时更换电池，避免设备失联。"));
        }

        return suggestions
            .OrderByDescending(suggestion => suggestion.Severity)
            .ThenBy(suggestion => suggestion.Id, StringComparer.Ordinal)
            .ToList();
    }

    private static bool IsOpen(object? value)
    {
        var text = value switch
        {
            JsonElement { ValueKind: JsonValueKind.String } element => element.GetString(),
            JsonElement { ValueKind: JsonValueKind.True } => "open",
            JsonElement { ValueKind: JsonValueKind.False } => "closed",
            null => null,
            _ => Convert.ToString(value, CultureInfo.InvariantCulture)
        };

        return text is not null
            && (text.Equals("open", StringComparison.OrdinalIgnoreCase)
                || text.Equals("opened", StringComparison.OrdinalIgnoreCase)
                || text.Equals("true", StringComparison.OrdinalIgnoreCase));
    }

    private static double? TryBattery(object? value)
    {
        if (value is null)
        {
            return null;
        }

        if (value is JsonElement element)
        {
            return element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out var number)
                ? number
                : null;
        }

        return double.TryParse(
            Convert.ToString(value, CultureInfo.InvariantCulture),
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out var parsed)
                ? parsed
                : null;
    }
}
