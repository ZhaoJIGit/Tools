using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using HomeAI.Ai.Agent;
using HomeAI.Ai.Conversations;
using HomeAI.Ai.Decision;
using HomeAI.Ai.Models;
using HomeAI.Domain.Enums;
using HomeAI.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HomeAI.IntegrationTests.Ai;

public sealed class DecisionTimelineApiTests : IClassFixture<TestWebAppFactory>
{
    private readonly TestWebAppFactory _factory;
    private readonly HttpClient _client;

    public DecisionTimelineApiTests(TestWebAppFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Returns_messages_reasoning_tool_invocations_and_verification()
    {
        var ct = TestContext.Current.CancellationToken;
        Guid conversationId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HomeAIDbContext>();
            var homeId = await db.Homes.Select(home => home.Id).FirstAsync(ct);
            var conversations = scope.ServiceProvider.GetRequiredService<IConversationStore>();

            var conversation = await conversations.CreateAsync(homeId, null, "时间线测试", null, ct);
            conversationId = conversation.Id;

            await conversations.AppendMessageAsync(
                conversationId,
                new ChatMessageAppend(ChatRole.User, "打开客厅灯"),
                ct);

            await conversations.AppendMessageAsync(
                conversationId,
                new ChatMessageAppend(
                    ChatRole.Assistant,
                    "已完成",
                    ReasoningContent: "先查询设备再执行",
                    ModelName: "deepseek-flash"),
                ct);

            var invocations = scope.ServiceProvider.GetRequiredService<IToolInvocationStore>();
            var verification = new VerificationReport(false,
            [
                new VerificationMismatch("客厅灯 / Power", "on", "Failed", "device.offline", "设备离线")
            ]);

            await invocations.RecordAsync(
                conversationId,
                null,
                new ToolCallRecord(
                    "call_1",
                    "ControlDevice",
                    """{"deviceRef":"客厅灯"}""",
                    ToolCallResult.Success(new JsonObject { ["status"] = "Failed" }),
                    12),
                verification,
                "corr-test",
                ct);
        }

        var timeline = await _client.GetFromJsonAsync<JsonElement>(
            $"/api/conversations/{conversationId}/timeline",
            ct);

        Assert.Equal("时间线测试", timeline.GetProperty("conversation").GetProperty("title").GetString());
        Assert.Equal(2, timeline.GetProperty("messages").GetArrayLength());
        Assert.Equal(
            "先查询设备再执行",
            timeline.GetProperty("messages")[1].GetProperty("reasoningContent").GetString());
        Assert.Equal(
            "deepseek-flash",
            timeline.GetProperty("messages")[1].GetProperty("modelName").GetString());

        var invocation = Assert.Single(timeline.GetProperty("invocations").EnumerateArray());
        Assert.Equal("ControlDevice", invocation.GetProperty("toolName").GetString());
        Assert.Contains("\"verification\"", invocation.GetProperty("resultJson").GetString(), StringComparison.OrdinalIgnoreCase);

        Assert.Equal(1, timeline.GetProperty("summary").GetProperty("toolCalls").GetInt32());
        Assert.Equal(0, timeline.GetProperty("summary").GetProperty("failures").GetInt32());
    }
}
