using System.Runtime.CompilerServices;
using HomeAI.Ai.Abstractions;
using HomeAI.Ai.Models;

namespace HomeAI.TestSupport.Ai;

/// <summary>
/// 按脚本返回流式事件的测试 Provider。不访问网络，不消耗真实额度。
/// </summary>
public sealed class ScriptedChatModelProvider : IChatModelProvider
{
    private readonly Queue<IReadOnlyList<ChatStreamEvent>> _responses = new();

    public string ProviderKey { get; init; } = "fake";

    public ModelCapabilities Capabilities { get; init; } = ModelCapabilities.Default;

    public List<ChatRequest> Requests { get; } = [];

    public int RemainingResponses => _responses.Count;

    public ScriptedChatModelProvider Enqueue(params ChatStreamEvent[] events)
    {
        _responses.Enqueue(events);
        return this;
    }

    public ScriptedChatModelProvider EnqueueText(
        string text,
        ChatFinishReason finishReason = ChatFinishReason.Stop,
        ChatUsage? usage = null)
    {
        return Enqueue(
            new ChatStreamEvent.ContentDelta(text),
            new ChatStreamEvent.Completed(finishReason, usage));
    }

    public ScriptedChatModelProvider EnqueueToolCall(ToolCall call, int index = 0)
    {
        var events = new List<ChatStreamEvent>
        {
            new ChatStreamEvent.ToolCallDelta(index, call.Id, call.Name, string.Empty)
        };

        foreach (var fragment in SplitIntoFragments(call.ArgumentsJson, 5))
        {
            events.Add(new ChatStreamEvent.ToolCallDelta(index, null, null, fragment));
        }

        events.Add(new ChatStreamEvent.ToolCallsCompleted([call]));
        events.Add(new ChatStreamEvent.Completed(ChatFinishReason.ToolCalls, null));

        _responses.Enqueue(events);
        return this;
    }

    public ScriptedChatModelProvider EnqueueFailure(
        string code,
        string message,
        bool retryable = false)
    {
        return Enqueue(new ChatStreamEvent.Failed(code, message, retryable));
    }

    public async IAsyncEnumerable<ChatStreamEvent> StreamAsync(
        ChatRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        Requests.Add(request);

        if (_responses.Count == 0)
        {
            yield return new ChatStreamEvent.Failed(
                "fake.no_script",
                "ScriptedChatModelProvider 没有可用脚本",
                Retryable: false);
            yield break;
        }

        var events = _responses.Dequeue();
        foreach (var streamEvent in events)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return streamEvent;
        }
    }

    private static IEnumerable<string> SplitIntoFragments(string value, int size)
    {
        for (var offset = 0; offset < value.Length; offset += size)
        {
            yield return value.Substring(offset, Math.Min(size, value.Length - offset));
        }
    }
}
