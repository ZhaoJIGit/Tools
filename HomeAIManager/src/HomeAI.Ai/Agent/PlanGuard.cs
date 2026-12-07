using System.Text.Json;
using HomeAI.Ai.Models;

namespace HomeAI.Ai.Agent;

public sealed record PlanGuardDecision(bool Allowed, string? Reason = null);

/// <summary>
/// 单次 Agent 运行的写操作守卫：
/// 同一轮/同一任务内对多个设备的单独写必须改为 ControlDevices 执行计划。
/// </summary>
public sealed class PlanGuard
{
    private readonly HashSet<string> _deviceRefs = new(StringComparer.OrdinalIgnoreCase);
    private bool _planUsed;

    public PlanGuardDecision Inspect(ToolDefinition definition, string argumentsJson)
    {
        if (definition.ReadOnly)
        {
            return new PlanGuardDecision(true);
        }

        if (string.Equals(definition.Name, "ControlDevices", StringComparison.OrdinalIgnoreCase))
        {
            _planUsed = true;
            return new PlanGuardDecision(true);
        }

        if (!string.Equals(definition.Name, "ControlDevice", StringComparison.OrdinalIgnoreCase)
            || _planUsed)
        {
            return new PlanGuardDecision(true);
        }

        var deviceRef = ReadDeviceReference(argumentsJson);

        if (string.IsNullOrWhiteSpace(deviceRef))
        {
            return new PlanGuardDecision(true);
        }

        if (_deviceRefs.Count == 0)
        {
            _deviceRefs.Add(deviceRef);
            return new PlanGuardDecision(true);
        }

        if (_deviceRefs.Contains(deviceRef))
        {
            return new PlanGuardDecision(true);
        }

        return new PlanGuardDecision(
            false,
            $"检测到对多个设备的单独写入（已有：{string.Join("、", _deviceRefs)}；本次：{deviceRef}）。"
            + "多设备写入必须使用 ControlDevices 生成一份执行计划。");
    }

    private static string? ReadDeviceReference(string argumentsJson)
    {
        try
        {
            using var document = JsonDocument.Parse(
                string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson);

            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            return document.RootElement.TryGetProperty("deviceRef", out var value)
                && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
