using System.Text.Json;
using System.Text.Json.Nodes;
using HomeAI.Ai.Agent;
using HomeAI.Ai.Models;
using HomeAI.Shared.Results;

namespace HomeAI.Ai.Decision;

public sealed record VerificationMismatch(
    string Scope,
    string Expected,
    string Actual,
    string? ErrorCode,
    string? Message);

public sealed record VerificationReport(
    bool Verified,
    IReadOnlyList<VerificationMismatch> Mismatches)
{
    public static VerificationReport Ok() => new(true, []);

    public bool HasMismatches => Mismatches.Count > 0;

    public string ToSummary()
        => Verified
            ? "执行验证通过：期望状态与实际上报一致。"
            : $"执行验证发现 {Mismatches.Count} 项差异："
                + string.Join("；", Mismatches.Select(mismatch =>
                    $"{mismatch.Scope} 期望「{mismatch.Expected}」，实际「{mismatch.Actual}」"
                    + (string.IsNullOrWhiteSpace(mismatch.Message) ? string.Empty : $"（{mismatch.Message}）")));
}

public interface IExecutionVerifier
{
    VerificationReport Verify(ToolCallRecord record);
}

/// <summary>
/// 对比工具声明的期望（参数）与设备/场景返回的实际状态。
/// 不重新调用设备；仅解释工具结果，避免假成功。
/// </summary>
public sealed class ExecutionVerifier : IExecutionVerifier
{
    public VerificationReport Verify(ToolCallRecord record)
    {
        if (record.Result.Error?.Code == ErrorCodes.SafetyConfirmationRequired)
        {
            return VerificationReport.Ok();
        }

        return record.ToolName switch
        {
            "ControlDevice" => VerifyCommand(record),
            "ControlDevices" => VerifyPlan(record),
            "ExecuteScene" => VerifyScene(record),
            _ => record.Result.Ok
                ? VerificationReport.Ok()
                : new VerificationReport(false,
                [
                    new VerificationMismatch(
                        record.ToolName,
                        "工具成功",
                        "失败",
                        record.Result.Error?.Code,
                        record.Result.Error?.Message)
                ])
        };
    }

    private static VerificationReport VerifyCommand(ToolCallRecord record)
    {
        using var arguments = Parse(record.ArgumentsJson);
        var root = arguments.RootElement;
        var device = ReadString(root, "deviceRef") ?? "未知设备";
        var capability = ReadString(root, "capability") ?? "未知能力";
        var action = ReadString(root, "action") ?? "未知动作";
        var expectedValue = root.TryGetProperty("parameters", out var parameters)
            && parameters.ValueKind == JsonValueKind.Object
            && parameters.TryGetProperty("value", out var value)
                ? Normalize(value)
                : null;
        var expected = $"{capability} {action}" + (expectedValue is null ? string.Empty : $"={expectedValue}");

        var data = record.Result.Data;
        var status = data?["status"]?.GetValue<string?>() ?? (record.Result.Ok ? "Succeeded" : "Failed");
        var observed = data?["observedValues"] is JsonObject observedValues
            ? Normalize(observedValues[capability])
            : null;
        var actual = status + (observed is null ? string.Empty : $"（实际值={observed}）");

        if (!record.Result.Ok || !string.Equals(status, "Succeeded", StringComparison.OrdinalIgnoreCase))
        {
            return Mismatch(device, expected, actual, record.Result.Error);
        }

        if (expectedValue is not null && observed is not null && !ValuesEqual(expectedValue, observed))
        {
            return Mismatch(device, expected, actual, record.Result.Error);
        }

        return VerificationReport.Ok();
    }

    private static VerificationReport VerifyPlan(ToolCallRecord record)
    {
        using var arguments = Parse(record.ArgumentsJson);
        var actions = arguments.RootElement.TryGetProperty("actions", out var array)
            && array.ValueKind == JsonValueKind.Array
                ? array.EnumerateArray().Select(item => item.Clone()).ToList()
                : [];

        var data = record.Result.Data;
        var steps = data?["steps"] as JsonArray;
        var mismatches = new List<VerificationMismatch>();

        if (steps is null)
        {
            if (!record.Result.Ok)
            {
                mismatches.Add(new VerificationMismatch(
                    "多设备计划",
                    "全部步骤成功",
                    "无步骤结果",
                    record.Result.Error?.Code,
                    record.Result.Error?.Message));
            }

            return mismatches.Count == 0
                ? VerificationReport.Ok()
                : new VerificationReport(false, mismatches);
        }

        for (var index = 0; index < steps.Count; index++)
        {
            var step = steps[index];
            var result = step?["result"];
            var status = result?["status"]?.GetValue<string?>() ?? "Unknown";

            if (string.Equals(status, "Succeeded", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var action = index < actions.Count ? actions[index] : default;
            var device = action.ValueKind == JsonValueKind.Object
                ? ReadString(action, "deviceRef") ?? $"步骤 {index + 1}"
                : $"步骤 {index + 1}";
            var capability = action.ValueKind == JsonValueKind.Object
                ? ReadString(action, "capability") ?? "未知能力"
                : "未知能力";

            mismatches.Add(new VerificationMismatch(
                $"{device} / {capability}",
                "Succeeded",
                status,
                result?["errorCode"]?.GetValue<string?>(),
                result?["errorMessage"]?.GetValue<string?>()));
        }

        return mismatches.Count == 0
            ? VerificationReport.Ok()
            : new VerificationReport(false, mismatches);
    }

    private static VerificationReport VerifyScene(ToolCallRecord record)
    {
        var data = record.Result.Data;
        var status = data?["status"]?.GetValue<string?>() ?? (record.Result.Ok ? "Succeeded" : "Failed");

        if (string.Equals(status, "Succeeded", StringComparison.OrdinalIgnoreCase))
        {
            return VerificationReport.Ok();
        }

        return Mismatch(
            "场景",
            "Succeeded",
            status,
            record.Result.Error);
    }

    private static VerificationReport Mismatch(
        string scope,
        string expected,
        string actual,
        ToolError? error)
        => new(false,
        [
            new VerificationMismatch(
                scope,
                expected,
                actual,
                error?.Code,
                error?.Message)
        ]);

    private static JsonDocument Parse(string argumentsJson)
        => JsonDocument.Parse(
            string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson);

    private static string? ReadString(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object
            && element.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;

    private static string? Normalize(JsonNode? node)
        => node switch
        {
            null => null,
            JsonValue value => value.TryGetValue<string>(out var text) ? text : value.ToJsonString(),
            _ => node.ToJsonString()
        };

    private static string? Normalize(JsonElement element)
        => element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            _ => element.GetRawText()
        };

    private static bool ValuesEqual(string expected, string observed)
    {
        if (string.Equals(expected, observed, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return double.TryParse(expected, out var expectedNumber)
            && double.TryParse(observed, out var observedNumber)
            && Math.Abs(expectedNumber - observedNumber) < 0.0001;
    }
}
