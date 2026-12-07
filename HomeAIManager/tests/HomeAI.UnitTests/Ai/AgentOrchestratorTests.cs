using System.Text.Json;
using HomeAI.Ai.Abstractions;
using HomeAI.Ai.Agent;
using HomeAI.Ai.Models;
using HomeAI.Ai.Tools;
using HomeAI.Domain.Enums;
using HomeAI.Shared.Results;
using HomeAI.TestSupport.Ai;
using Microsoft.Extensions.Logging.Abstractions;

namespace HomeAI.UnitTests.Ai;

public sealed class AgentOrchestratorTests
{
    [Fact]
    public async Task No_tool_calls_returns_final_text()
    {
        var ct = TestContext.Current.CancellationToken;
        var provider = new ScriptedChatModelProvider().EnqueueText("你好");
        var orchestrator = CreateOrchestrator(provider, new RecordingTool());

        var events = await RunAsync(orchestrator, provider, ct);
        var completed = Assert.Single(events.OfType<AgentEvent.Completed>());

        Assert.Equal("你好", completed.Result.FinalText);
        Assert.Empty(completed.Result.ToolCalls);
        Assert.Equal(1, completed.Result.Iterations);
    }

    [Fact]
    public async Task Tool_call_is_executed_and_result_is_fed_back()
    {
        var ct = TestContext.Current.CancellationToken;
        var tool = new RecordingTool();
        var provider = new ScriptedChatModelProvider()
            .EnqueueToolCall(new ToolCall("call_1", "DoThing", """{"value":1}"""))
            .EnqueueText("已完成");
        var orchestrator = CreateOrchestrator(provider, tool);

        var events = await RunAsync(orchestrator, provider, ct);
        var completed = Assert.Single(events.OfType<AgentEvent.Completed>());

        Assert.Equal("已完成", completed.Result.FinalText);
        Assert.Equal(1, tool.Calls);
        Assert.Single(completed.Result.ToolCalls);

        var secondRequest = provider.Requests[1];
        var toolMessage = Assert.Single(
            secondRequest.Messages,
            message => message.Role == ChatRole.Tool);
        Assert.Equal("call_1", toolMessage.ToolCallId);
        Assert.Contains("ok", toolMessage.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Repeated_tool_call_is_served_from_turn_cache()
    {
        var ct = TestContext.Current.CancellationToken;
        var tool = new RecordingTool();
        var call = new ToolCall("call_1", "DoThing", "{}");
        var provider = new ScriptedChatModelProvider()
            .EnqueueToolCall(call)
            .EnqueueToolCall(call)
            .EnqueueText("完成");
        var orchestrator = CreateOrchestrator(provider, tool);

        var events = await RunAsync(orchestrator, provider, ct);

        Assert.Equal(1, tool.Calls);
        Assert.Equal(2, events.OfType<AgentEvent.ToolCallCompleted>().Count());
    }

    [Fact]
    public async Task Iteration_limit_returns_failure()
    {
        var ct = TestContext.Current.CancellationToken;
        var tool = new RecordingTool();
        var provider = new ScriptedChatModelProvider();

        for (var index = 0; index < 5; index++)
        {
            provider.EnqueueToolCall(new ToolCall($"call_{index}", "DoThing", "{}"));
        }

        var orchestrator = CreateOrchestrator(provider, tool);
        var request = Request(provider, maxIterations: 2);

        var events = new List<AgentEvent>();
        await foreach (var item in orchestrator.RunAsync(request, ct))
        {
            events.Add(item);
        }

        var failed = Assert.Single(events.OfType<AgentEvent.Failed>());
        Assert.Equal(ErrorCodes.AiIterationLimit, failed.Code);
    }

    [Fact]
    public async Task Provider_failure_is_propagated()
    {
        var ct = TestContext.Current.CancellationToken;
        var provider = new ScriptedChatModelProvider()
            .EnqueueFailure(ErrorCodes.AiRateLimited, "限流", retryable: true);
        var orchestrator = CreateOrchestrator(provider, new RecordingTool());

        var events = await RunAsync(orchestrator, provider, ct);

        var failed = Assert.Single(events.OfType<AgentEvent.Failed>());
        Assert.Equal(ErrorCodes.AiRateLimited, failed.Code);
        Assert.True(failed.Retryable);
    }

    [Fact]
    public async Task Tool_failure_is_returned_to_model_without_aborting()
    {
        var ct = TestContext.Current.CancellationToken;
        var tool = new RecordingTool
        {
            Result = ToolCallResult.Failure(ErrorCodes.DeviceOffline, "设备离线")
        };
        var provider = new ScriptedChatModelProvider()
            .EnqueueToolCall(new ToolCall("call_1", "DoThing", "{}"))
            .EnqueueText("设备离线，未执行");
        var orchestrator = CreateOrchestrator(provider, tool);

        var events = await RunAsync(orchestrator, provider, ct);
        var completed = Assert.Single(events.OfType<AgentEvent.Completed>());

        Assert.Equal("设备离线，未执行", completed.Result.FinalText);
        Assert.Equal(ErrorCodes.DeviceOffline, completed.Result.ToolCalls[0].Result.Error!.Code);
    }

    [Fact]
    public async Task Safety_confirmation_stops_run_and_emits_token()
    {
        var ct = TestContext.Current.CancellationToken;
        var tool = new RecordingTool
        {
            Result = ToolCallResult.Failure(
                ErrorCodes.SafetyConfirmationRequired,
                "开启门锁需要用户确认")
        };
        var provider = new ScriptedChatModelProvider()
            .EnqueueToolCall(new ToolCall("call_1", "DoThing", """{"deviceRef":"门锁"}"""))
            .EnqueueText("不应继续");
        var orchestrator = CreateOrchestrator(provider, tool);

        var events = await RunAsync(orchestrator, provider, ct);

        var confirmation = Assert.Single(events.OfType<AgentEvent.ConfirmationRequired>());
        Assert.NotEqual(Guid.Empty, confirmation.Token);
        Assert.Contains("开启门锁需要用户确认", confirmation.Summary);
        Assert.Empty(events.OfType<AgentEvent.Completed>());
        Assert.Equal(1, tool.Calls);
    }

    private static AgentOrchestrator CreateOrchestrator(
        ScriptedChatModelProvider provider,
        RecordingTool tool)
    {
        var registry = new ToolRegistry([tool], NullLogger<ToolRegistry>.Instance);
        return new AgentOrchestrator(
            new StaticChatModelProviderFactory(provider),
            registry,
            new ConfirmationService(new HomeAI.TestSupport.FakeClock()),
            NullLogger<AgentOrchestrator>.Instance);
    }

    private static AgentTurnRequest Request(ScriptedChatModelProvider provider, int maxIterations = 3)
        => new(
            new ChatRequest(
                "fake-model",
                [new ChatMessageDto(ChatRole.User, "打开客厅灯")]),
            new ToolContext(Guid.NewGuid(), Actor: ActorType.Ai),
            Options: new AgentRunOptions(MaxIterations: maxIterations));

    private static async Task<List<AgentEvent>> RunAsync(
        AgentOrchestrator orchestrator,
        ScriptedChatModelProvider provider,
        CancellationToken cancellationToken)
    {
        var request = Request(provider);
        var events = new List<AgentEvent>();

        await foreach (var item in orchestrator.RunAsync(request, cancellationToken))
        {
            events.Add(item);
        }

        return events;
    }

    private sealed class RecordingTool : IAgentTool
    {
        public int Calls { get; private set; }

        public ToolCallResult Result { get; set; } = ToolCallResult.Success(
            new System.Text.Json.Nodes.JsonObject { ["ok"] = true });

        public ToolDefinition Definition { get; } = new(
            "DoThing",
            "测试工具",
            ToolSchema.EmptyObject(),
            ReadOnly: false);

        public Task<ToolCallResult> ExecuteAsync(
            ToolContext context,
            JsonElement arguments,
            CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(Result);
        }
    }
}
