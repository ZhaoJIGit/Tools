using System.Text.Json;
using System.Text.Json.Nodes;
using HomeAI.Ai.Abstractions;
using HomeAI.Ai.Agent;
using HomeAI.Ai.Models;
using HomeAI.Ai.Tools;
using HomeAI.Domain.Enums;
using HomeAI.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;

namespace HomeAI.UnitTests.Ai;

public sealed class ConfirmationServiceTests
{
    private const string Args =
        """{"deviceRef":"门锁","capability":"LockState","action":"unlock"}""";

    [Fact]
    public async Task Confirmed_token_executes_once_and_repeat_is_idempotent()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new FakeClock();
        var service = new ConfirmationService(clock);
        var tool = new CountingTool("ControlDevice");
        var registry = new ToolRegistry([tool], NullLogger<ToolRegistry>.Instance);
        var snapshot = service.Create(Context(), "ControlDevice", Args, "开启门锁需要用户确认");

        Assert.Equal(ConfirmationStatus.Pending, service.Get(snapshot.Token)!.Status);
        Assert.Contains("门锁", snapshot.Summary);

        var first = await service.ConfirmAsync(snapshot.Token, registry, ct);
        var second = await service.ConfirmAsync(snapshot.Token, registry, ct);

        Assert.NotNull(first);
        Assert.Equal(ConfirmationStatus.Confirmed, first!.Status);
        Assert.True(first.Ok);
        Assert.Equal(1, tool.Calls);
        Assert.True(tool.LastContext!.UserConfirmed);

        Assert.NotNull(second);
        Assert.Equal(ConfirmationStatus.Confirmed, second!.Status);
        Assert.Equal(1, tool.Calls);
    }

    [Fact]
    public async Task Rejected_token_never_executes()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new FakeClock();
        var service = new ConfirmationService(clock);
        var tool = new CountingTool("ControlDevice");
        var registry = new ToolRegistry([tool], NullLogger<ToolRegistry>.Instance);
        var snapshot = service.Create(Context(), "ControlDevice", Args, null);

        var rejected = service.Reject(snapshot.Token);
        var result = await service.ConfirmAsync(snapshot.Token, registry, ct);

        Assert.Equal(ConfirmationStatus.Rejected, rejected!.Status);
        Assert.Equal(ConfirmationStatus.Rejected, result!.Status);
        Assert.Equal(0, tool.Calls);
    }

    [Fact]
    public async Task Token_expires_after_sixty_seconds_without_execution()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new FakeClock();
        var service = new ConfirmationService(clock);
        var tool = new CountingTool("ControlDevice");
        var registry = new ToolRegistry([tool], NullLogger<ToolRegistry>.Instance);
        var snapshot = service.Create(Context(), "ControlDevice", Args, null);

        clock.AdvanceSeconds(60);

        Assert.Equal(ConfirmationStatus.Expired, service.Get(snapshot.Token)!.Status);

        var result = await service.ConfirmAsync(snapshot.Token, registry, ct);

        Assert.Equal(ConfirmationStatus.Expired, result!.Status);
        Assert.Equal(0, tool.Calls);
    }

    [Fact]
    public void Unknown_token_returns_null()
    {
        var service = new ConfirmationService(new FakeClock());

        Assert.Null(service.Get(Guid.NewGuid()));
        Assert.Null(service.Reject(Guid.NewGuid()));
    }

    private static ToolContext Context()
        => new(Guid.NewGuid(), Guid.NewGuid(), ActorType.Ai);

    private sealed class CountingTool : IAgentTool
    {
        public CountingTool(string name)
        {
            Definition = new ToolDefinition(name, "测试工具", ToolSchema.EmptyObject(), ReadOnly: false);
        }

        public int Calls { get; private set; }

        public ToolContext? LastContext { get; private set; }

        public ToolDefinition Definition { get; }

        public Task<ToolCallResult> ExecuteAsync(
            ToolContext context,
            JsonElement arguments,
            CancellationToken cancellationToken = default)
        {
            Calls++;
            LastContext = context;

            return Task.FromResult(ToolCallResult.Success(new JsonObject { ["ok"] = true }));
        }
    }
}
