using System.Text.Json;
using HomeAI.Ai.Models;
using HomeAI.Domain.Enums;
using HomeAI.TestSupport.Ai;

namespace HomeAI.UnitTests.Ai;

public sealed class ScriptedChatModelProviderTests
{
    [Fact]
    public async Task Yields_text_completion_and_records_request()
    {
        var provider = new ScriptedChatModelProvider()
            .EnqueueText("你好", usage: new ChatUsage(10, 5));

        var events = await CollectAsync(provider, Request(), TestContext.Current.CancellationToken);

        Assert.Collection(
            events,
            e => Assert.Equal("你好", Assert.IsType<ChatStreamEvent.ContentDelta>(e).Text),
            e =>
            {
                var completed = Assert.IsType<ChatStreamEvent.Completed>(e);
                Assert.Equal(ChatFinishReason.Stop, completed.FinishReason);
                Assert.Equal(15, completed.Usage!.TotalTokens);
            });

        var request = Assert.Single(provider.Requests);
        Assert.Equal("fake-model", request.Model);
        Assert.Equal(0, provider.RemainingResponses);
    }

    [Fact]
    public async Task Tool_call_fragments_reassemble_to_valid_json()
    {
        var call = new ToolCall("call-1", "GetDeviceStatus", """{"deviceId":"abc","capability":"Power"}""");
        var provider = new ScriptedChatModelProvider().EnqueueToolCall(call);

        var events = await CollectAsync(provider, Request(), TestContext.Current.CancellationToken);

        var arguments = string.Concat(events
            .OfType<ChatStreamEvent.ToolCallDelta>()
            .Select(delta => delta.ArgumentsFragment));

        using var document = JsonDocument.Parse(arguments);
        Assert.Equal("abc", document.RootElement.GetProperty("deviceId").GetString());
        Assert.Equal("Power", document.RootElement.GetProperty("capability").GetString());

        var completed = Assert.Single(events.OfType<ChatStreamEvent.ToolCallsCompleted>());
        Assert.Single(completed.Calls);
        Assert.Equal("call-1", completed.Calls[0].Id);
        Assert.Equal(ChatFinishReason.ToolCalls, Assert.Single(events.OfType<ChatStreamEvent.Completed>()).FinishReason);
    }

    [Fact]
    public async Task Multiple_scripted_responses_are_returned_in_order()
    {
        var provider = new ScriptedChatModelProvider()
            .EnqueueText("first")
            .EnqueueText("second");

        var first = await CollectAsync(provider, Request(), TestContext.Current.CancellationToken);
        var second = await CollectAsync(provider, Request(), TestContext.Current.CancellationToken);

        Assert.Equal("first", Assert.IsType<ChatStreamEvent.ContentDelta>(first[0]).Text);
        Assert.Equal("second", Assert.IsType<ChatStreamEvent.ContentDelta>(second[0]).Text);
        Assert.Equal(2, provider.Requests.Count);
    }

    [Fact]
    public async Task Missing_script_returns_failure_event()
    {
        var provider = new ScriptedChatModelProvider();

        var events = await CollectAsync(provider, Request(), TestContext.Current.CancellationToken);

        var failed = Assert.IsType<ChatStreamEvent.Failed>(Assert.Single(events));
        Assert.Equal("fake.no_script", failed.Code);
        Assert.False(failed.Retryable);
    }

    [Fact]
    public async Task Cancelled_token_stops_the_stream()
    {
        var provider = new ScriptedChatModelProvider().EnqueueText("never");
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(
            TestContext.Current.CancellationToken);
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in provider.StreamAsync(Request(), cancellation.Token))
            {
            }
        });
    }

    private static ChatRequest Request()
        => new("fake-model", [new ChatMessageDto(ChatRole.User, "hello")]);

    private static async Task<List<ChatStreamEvent>> CollectAsync(
        ScriptedChatModelProvider provider,
        ChatRequest request,
        CancellationToken cancellationToken = default)
    {
        var events = new List<ChatStreamEvent>();

        await foreach (var streamEvent in provider.StreamAsync(request, cancellationToken))
        {
            events.Add(streamEvent);
        }

        return events;
    }
}
