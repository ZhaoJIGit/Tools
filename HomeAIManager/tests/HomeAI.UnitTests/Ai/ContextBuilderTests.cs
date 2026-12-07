using HomeAI.Ai.Conversations;
using HomeAI.Domain.Enums;

namespace HomeAI.UnitTests.Ai;

public sealed class ContextBuilderTests
{
    private readonly ContextBuilder _builder = new(new TokenEstimator());

    [Fact]
    public void Includes_system_prompt_summary_and_recent_history()
    {
        var conversation = Conversation() with { Summary = "用户喜欢 24 度" };
        var history = Enumerable.Range(1, 20)
            .Select(index => Message(index, index % 2 == 0 ? ChatRole.Assistant : ChatRole.User, $"消息 {index}"))
            .ToList();

        var context = _builder.Build(
            conversation,
            history,
            options: new ContextBuildOptions(MaxHistoryMessages: 6));

        Assert.Equal(ChatRole.System, context.Messages[0].Role);
        Assert.Contains("家庭 AI 管家", context.Messages[0].Content);
        Assert.True(context.SummaryIncluded);
        Assert.Contains(context.Messages, message => message.Content.Contains("此前对话摘要"));
        Assert.Equal(8, context.Messages.Count);
        Assert.Equal("消息 20", context.Messages[^1].Content);
        Assert.True(context.Truncated);
    }

    [Fact]
    public void Reasoning_content_is_never_replayed()
    {
        var history = new List<ChatMessageRecord>
        {
            Message(1, ChatRole.User, "你好"),
            Message(2, ChatRole.Assistant, "回复", reasoning: "内部推理")
        };

        var context = _builder.Build(Conversation(), history);

        Assert.DoesNotContain(context.Messages, message => message.Content.Contains("内部推理"));
        Assert.All(context.Messages, message => Assert.Null(message.ReasoningContent));
    }

    [Fact]
    public void Tool_results_are_truncated()
    {
        var history = new List<ChatMessageRecord>
        {
            Message(1, ChatRole.User, "查询"),
            Message(2, ChatRole.Assistant, string.Empty),
            Message(3, ChatRole.Tool, new string('x', 3000), toolCallId: "call_1")
        };

        var context = _builder.Build(
            Conversation(),
            history,
            options: new ContextBuildOptions(MaxToolResultCharacters: 100));

        var tool = Assert.Single(context.Messages, message => message.Role == ChatRole.Tool);
        Assert.Contains("已截断", tool.Content, StringComparison.Ordinal);
        Assert.True(tool.Content.Length < 200);
    }

    [Fact]
    public void Budget_trims_oldest_history_but_keeps_latest_user_message()
    {
        var history = Enumerable.Range(1, 10)
            .Select(index => Message(index, ChatRole.User, new string('x', 400)))
            .ToList();

        var context = _builder.Build(
            Conversation(),
            history,
            options: new ContextBuildOptions(MaxHistoryMessages: 10, MaxContextTokens: 40));

        Assert.True(context.Truncated);
        Assert.True(context.Messages.Count < 11);
        Assert.Equal(new string('x', 400), context.Messages[^1].Content);
    }

    [Fact]
    public void Leading_tool_messages_are_dropped()
    {
        var history = new List<ChatMessageRecord>
        {
            Message(1, ChatRole.Tool, "孤立工具结果"),
            Message(2, ChatRole.User, "最新问题")
        };

        var context = _builder.Build(
            Conversation(),
            history,
            options: new ContextBuildOptions(MaxHistoryMessages: 2));

        Assert.DoesNotContain(context.Messages, message => message.Content == "孤立工具结果");
        Assert.Equal("最新问题", context.Messages[^1].Content);
    }

    [Fact]
    public void Preference_and_memory_sections_are_injected()
    {
        var context = _builder.Build(
            Conversation(),
            [],
            preferenceLines: ["- 温度偏好：24（显式配置）"],
            memoryLines: ["- 用户喜欢暖色灯光（置信度 80%，来源：手动录入）"]);

        var system = context.Messages[0].Content;
        Assert.Contains("用户偏好（显式配置", system);
        Assert.Contains("温度偏好：24", system);
        Assert.Contains("长期记忆", system);
        Assert.Contains("用户喜欢暖色灯光", system);
    }

    [Fact]
    public void Token_estimator_handles_chinese_and_english()
    {
        var estimator = new TokenEstimator();

        Assert.Equal(0, estimator.Estimate(string.Empty));
        Assert.True(estimator.Estimate("你好世界") >= 2);
        Assert.True(estimator.Estimate("hello world") >= 1);
        Assert.True(estimator.Estimate(new string('你', 100)) > estimator.Estimate("hello"));
    }

    private static ConversationRecord Conversation()
        => new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            null,
            "测试会话",
            null,
            0,
            null,
            0,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow);

    private static ChatMessageRecord Message(
        int seq,
        ChatRole role,
        string content,
        string? reasoning = null,
        string? toolCallId = null)
        => new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            seq,
            role,
            content,
            reasoning,
            null,
            toolCallId,
            null,
            DateTimeOffset.UtcNow);
}
