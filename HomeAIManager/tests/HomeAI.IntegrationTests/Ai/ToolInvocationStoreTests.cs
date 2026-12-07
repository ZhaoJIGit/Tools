using System.Text.Json.Nodes;
using HomeAI.Ai.Agent;
using HomeAI.Ai.Decision;
using HomeAI.Ai.Models;
using HomeAI.Infrastructure.Persistence.Conversations;
using HomeAI.TestSupport;
using HomeAI.Shared.Results;
using Microsoft.EntityFrameworkCore;

namespace HomeAI.IntegrationTests.Ai;

public sealed class ToolInvocationStoreTests
{
    [Fact]
    public async Task Records_tool_result_with_verification_and_lists_by_status()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new FakeClock();
        await using var database = new TempSqliteDatabase();

        await using var db = database.CreateContext(clock);
        await db.Database.MigrateAsync(ct);
        var store = new ToolInvocationStore(db, clock);

        var failure = new ToolCallRecord(
            "call_1",
            "ControlDevice",
            """{"deviceRef":"客厅灯"}""",
            new ToolCallResult(false, new JsonObject { ["status"] = "Failed" },
                new ToolError(ErrorCodes.DeviceOffline, "设备离线")),
            25);

        var verification = new VerificationReport(false,
        [
            new VerificationMismatch("客厅灯 / Power", "Power on", "Failed", ErrorCodes.DeviceOffline, "设备离线")
        ]);

        await store.RecordAsync(null, null, failure, verification, "corr-1", ct);

        var success = new ToolCallRecord(
            "call_2",
            "ControlDevice",
            """{"deviceRef":"主卧灯"}""",
            ToolCallResult.Success(new JsonObject { ["status"] = "Succeeded" }),
            8);

        await store.RecordAsync(null, null, success, VerificationReport.Ok(), "corr-2", ct);

        var list = await store.ListAsync(null, 10, ct);

        Assert.Equal(2, list.Count);
        var failed = Assert.Single(list, item => item.ToolCallId == "call_1");
        Assert.Equal("Failed", failed.Status);
        Assert.Equal(ErrorCodes.DeviceOffline, failed.ErrorCode);
        Assert.Contains("\"verification\"", failed.ResultJson, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Power", failed.ResultJson, StringComparison.Ordinal);
        Assert.Equal("Succeeded", list.Single(item => item.ToolCallId == "call_2").Status);
    }
}
