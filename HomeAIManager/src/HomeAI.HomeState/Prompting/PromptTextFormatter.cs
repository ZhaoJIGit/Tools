using System.Globalization;
using System.Text;
using System.Text.Json;
using HomeAI.HomeState.Abstractions;

namespace HomeAI.HomeState.Prompting;

/// <summary>把家庭快照、显式偏好与记忆事实格式化为系统提示中的短句。</summary>
public static class PromptTextFormatter
{
    private static readonly IReadOnlyDictionary<string, string> PreferenceLabels =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["temperature"] = "温度偏好",
            ["target_temperature"] = "空调温度偏好",
            ["brightness"] = "亮度偏好",
            ["color_temperature"] = "色温偏好",
            ["sleep_schedule"] = "作息偏好",
            ["wake_time"] = "起床时间偏好",
            ["night_light"] = "夜灯偏好",
            ["volume"] = "音量偏好"
        };

    public static string FormatHome(HomeSnapshot snapshot)
    {
        var builder = new StringBuilder();
        builder.AppendLine($"在家状态：{Occupancy(snapshot.Occupancy)}");
        builder.AppendLine($"昼夜：{(snapshot.IsNight ? "夜间" : "白天")}");
        builder.AppendLine($"门锁：{Lock(snapshot.FrontDoorLock)}");
        builder.AppendLine($"燃气：{Gas(snapshot.Gas)}");
        builder.AppendLine($"灯光：{snapshot.LightsOn}/{snapshot.LightsTotal} 开");
        builder.AppendLine($"设备在线：{snapshot.DevicesOnline}/{snapshot.DevicesTotal}");

        foreach (var room in snapshot.Rooms)
        {
            builder.Append("- 房间「").Append(room.Name).Append("」：")
                .Append("占用 ").Append(Occupancy(room.Occupancy))
                .Append("，灯光 ").Append(room.LightsOn).Append('/').Append(room.LightsTotal)
                .Append("，温度 ").Append(FormatNullable(room.Temperature, "℃"))
                .Append("，湿度 ").Append(FormatNullable(room.Humidity, "%"))
                .Append("，光照 ").Append(FormatNullable(room.Illuminance, "lx"))
                .AppendLine();
        }

        return builder.ToString().TrimEnd();
    }

    public static IReadOnlyList<string> FormatPreferences(IEnumerable<UserPreference> preferences)
        => preferences
            .OrderBy(preference => preference.Key, StringComparer.OrdinalIgnoreCase)
            .Select(preference =>
            {
                var label = PreferenceLabels.GetValueOrDefault(preference.Key, preference.Key);
                return $"- {label}：{FormatValue(preference.ValueJson)}（显式配置）";
            })
            .ToList();

    public static IReadOnlyList<string> FormatMemories(IEnumerable<MemoryRecord> memories)
        => memories
            .Select(memory =>
            {
                var tags = memory.Tags.Count == 0 ? string.Empty : $"标签：{string.Join('/', memory.Tags)}，";
                var source = memory.SourceConversationId is null ? "手动录入" : "会话记录";
                var confidence = Math.Round(Math.Clamp(memory.Confidence, 0, 1) * 100);
                return $"- {memory.Fact}（置信度 {confidence}%，{tags}来源：{source}）";
            })
            .ToList();

    public static string FormatValue(string valueJson)
    {
        try
        {
            using var document = JsonDocument.Parse(valueJson);
            var root = document.RootElement;

            return root.ValueKind switch
            {
                JsonValueKind.String => root.GetString() ?? string.Empty,
                JsonValueKind.Number => root.GetRawText(),
                JsonValueKind.True => "是",
                JsonValueKind.False => "否",
                JsonValueKind.Null => "未设置",
                _ => root.GetRawText()
            };
        }
        catch (JsonException)
        {
            return valueJson;
        }
    }

    private static string FormatNullable(double? value, string unit)
        => value is null ? "未知" : value.Value.ToString(CultureInfo.InvariantCulture) + unit;

    private static string Occupancy(OccupancyState state) => state switch
    {
        OccupancyState.Occupied => "有人",
        OccupancyState.Empty => "无人",
        _ => "未知"
    };

    private static string Lock(HomeLockState state) => state switch
    {
        HomeLockState.Locked => "已上锁",
        HomeLockState.Unlocked => "未上锁",
        _ => "未知"
    };

    private static string Gas(HomeGasState state) => state switch
    {
        HomeGasState.Normal => "正常",
        HomeGasState.Alert => "告警",
        _ => "未知"
    };
}
