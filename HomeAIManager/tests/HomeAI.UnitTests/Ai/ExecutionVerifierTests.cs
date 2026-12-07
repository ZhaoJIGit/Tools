using System.Text.Json.Nodes;
using HomeAI.Ai.Agent;
using HomeAI.Ai.Decision;
using HomeAI.Ai.Models;
using HomeAI.Shared.Results;

namespace HomeAI.UnitTests.Ai;

public sealed class ExecutionVerifierTests
{
    private readonly ExecutionVerifier _verifier = new();

    [Fact]
    public void Successful_command_with_matching_value_is_verified()
    {
        var record = Record(
            "ControlDevice",
            """{"deviceRef":"客厅灯","capability":"Brightness","action":"set","parameters":{"value":60}}""",
            ToolCallResult.Success(new JsonObject
            {
                ["status"] = "Succeeded",
                ["observedValues"] = new JsonObject { ["Brightness"] = 60 }
            }));

        var report = _verifier.Verify(record);

        Assert.True(report.Verified);
        Assert.Empty(report.Mismatches);
    }

    [Fact]
    public void Unverified_command_reports_mismatch()
    {
        var record = Record(
            "ControlDevice",
            """{"deviceRef":"客厅灯","capability":"Power","action":"on"}""",
            new ToolCallResult(true, new JsonObject
            {
                ["status"] = "Unverified",
                ["observedValues"] = new JsonObject { ["Power"] = "off" }
            }, new ToolError(ErrorCodes.DeviceVerificationFailed, "未达到目标状态")));

        var report = _verifier.Verify(record);

        Assert.False(report.Verified);
        var mismatch = Assert.Single(report.Mismatches);
        Assert.Contains("客厅灯", mismatch.Scope);
        Assert.Contains("Unverified", mismatch.Actual);
    }

    [Fact]
    public void Partial_plan_failure_is_reported_per_step()
    {
        var record = Record(
            "ControlDevices",
            """{"actions":[{"deviceRef":"客厅灯","capability":"Power","action":"on"},{"deviceRef":"主卧灯","capability":"Power","action":"off"}]}""",
            new ToolCallResult(true, new JsonObject
            {
                ["success"] = false,
                ["steps"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["index"] = 0,
                        ["result"] = new JsonObject { ["status"] = "Succeeded" }
                    },
                    new JsonObject
                    {
                        ["index"] = 1,
                        ["result"] = new JsonObject
                        {
                            ["status"] = "Failed",
                            ["errorCode"] = ErrorCodes.DeviceOffline,
                            ["errorMessage"] = "设备离线"
                        }
                    }
                }
            }));

        var report = _verifier.Verify(record);

        Assert.False(report.Verified);
        var mismatch = Assert.Single(report.Mismatches);
        Assert.Contains("主卧灯", mismatch.Scope);
        Assert.Equal("Failed", mismatch.Actual);
    }

    [Fact]
    public void Failed_scene_is_reported()
    {
        var record = Record(
            "ExecuteScene",
            """{"sceneRef":"观影模式"}""",
            new ToolCallResult(false, new JsonObject { ["status"] = "PartiallyFailed" },
                new ToolError(ErrorCodes.SceneExecutionFailed, "部分设备离线")));

        var report = _verifier.Verify(record);

        Assert.False(report.Verified);
        Assert.Contains("PartiallyFailed", report.Mismatches[0].Actual);
    }

    [Fact]
    public void Confirmation_required_is_not_counted_as_failure()
    {
        var record = Record(
            "ControlDevice",
            "{}",
            ToolCallResult.Failure(ErrorCodes.SafetyConfirmationRequired, "需要确认"));

        Assert.True(_verifier.Verify(record).Verified);
    }

    private static ToolCallRecord Record(string toolName, string arguments, ToolCallResult result)
        => new("call_1", toolName, arguments, result, 10);
}
