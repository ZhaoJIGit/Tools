using HomeAI.Ai.Agent;
using HomeAI.Ai.Models;
using HomeAI.Ai.Tools;

namespace HomeAI.UnitTests.Ai;

public sealed class PlanGuardTests
{
    private static readonly ToolDefinition ControlDevice = new(
        "ControlDevice",
        "单设备控制",
        ToolSchema.EmptyObject(),
        ReadOnly: false);

    private static readonly ToolDefinition ControlDevices = new(
        "ControlDevices",
        "多设备计划",
        ToolSchema.EmptyObject(),
        ReadOnly: false);

    private static readonly ToolDefinition ReadTool = new(
        "GetDeviceStatus",
        "读取设备",
        ToolSchema.EmptyObject(),
        ReadOnly: true);

    [Fact]
    public void Single_device_writes_are_allowed_and_repeated_device_is_allowed()
    {
        var guard = new PlanGuard();

        Assert.True(guard.Inspect(ControlDevice, """{"deviceRef":"客厅灯"}""").Allowed);
        Assert.True(guard.Inspect(ControlDevice, """{"deviceRef":"客厅灯"}""").Allowed);
    }

    [Fact]
    public void Second_device_without_plan_is_blocked()
    {
        var guard = new PlanGuard();

        guard.Inspect(ControlDevice, """{"deviceRef":"客厅灯"}""");
        var decision = guard.Inspect(ControlDevice, """{"deviceRef":"主卧灯"}""");

        Assert.False(decision.Allowed);
        Assert.Contains("ControlDevices", decision.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_only_tools_do_not_count_as_device_writes()
    {
        var guard = new PlanGuard();

        guard.Inspect(ReadTool, """{"deviceRef":"客厅灯"}""");
        var decision = guard.Inspect(ControlDevice, """{"deviceRef":"主卧灯"}""");

        Assert.True(decision.Allowed);
    }

    [Fact]
    public void Using_execution_plan_marks_run_as_plan_based()
    {
        var guard = new PlanGuard();

        Assert.True(guard.Inspect(ControlDevices, """{"actions":[]}""").Allowed);
        Assert.True(guard.Inspect(ControlDevice, """{"deviceRef":"主卧灯"}""").Allowed);
    }
}
