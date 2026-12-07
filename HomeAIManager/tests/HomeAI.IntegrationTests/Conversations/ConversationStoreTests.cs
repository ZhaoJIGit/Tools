using HomeAI.Ai.Conversations;
using HomeAI.Domain.Entities;
using HomeAI.Domain.Enums;
using HomeAI.Infrastructure.Persistence.Conversations;
using HomeAI.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace HomeAI.IntegrationTests.Conversations;

public sealed class ConversationStoreTests
{
    [Fact]
    public async Task Creates_conversation_appends_sequential_messages_and_summary()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = new TempSqliteDatabase();
        var clock = new FakeClock();
        var ids = new SequentialIdGenerator();

        await using var db = database.CreateContext(clock, ids);
        await db.Database.MigrateAsync(ct);

        var home = new Home { Name = "测试家庭" };
        db.Homes.Add(home);
        await db.SaveChangesAsync(ct);

        var store = new ConversationStore(db, clock);
        var conversation = await store.CreateAsync(home.Id, null, "灯光控制", null, ct);

        var user = await store.AppendMessageAsync(
            conversation.Id,
            new ChatMessageAppend(ChatRole.User, "打开客厅灯"),
            ct);

        var assistant = await store.AppendMessageAsync(
            conversation.Id,
            new ChatMessageAppend(
                ChatRole.Assistant,
                string.Empty,
                ToolCalls: [new HomeAI.Ai.Models.ToolCall("call_1", "ControlDevice", "{}")],
                ModelName: "deepseek-flash"),
            ct);

        var tool = await store.AppendMessageAsync(
            conversation.Id,
            new ChatMessageAppend(
                ChatRole.Tool,
                "{\"ok\":true}",
                ToolCallId: "call_1"),
            ct);

        Assert.Equal(1, user.Seq);
        Assert.Equal(2, assistant.Seq);
        Assert.Equal(3, tool.Seq);
        Assert.Single(assistant.ToolCalls!);
        Assert.Equal("call_1", tool.ToolCallId);

        await store.UpdateSummaryAsync(conversation.Id, "用户要求开灯", 2, ct);

        var reloaded = await store.GetAsync(conversation.Id, ct);
        Assert.NotNull(reloaded);
        Assert.Equal(3, reloaded.MessageCount);
        Assert.Equal("用户要求开灯", reloaded.Summary);
        Assert.Equal(2, reloaded.SummarizedThroughSeq);

        var messages = await store.GetMessagesAsync(conversation.Id, 10, ct);
        Assert.Equal(3, messages.Count);
        Assert.Equal(ChatRole.Tool, messages[^1].Role);

        var list = await store.ListAsync(home.Id, 10, ct);
        Assert.Single(list);
    }

    [Fact]
    public async Task Appending_to_missing_conversation_throws()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = new TempSqliteDatabase();
        var clock = new FakeClock();

        await using var db = database.CreateContext(clock, new SequentialIdGenerator());
        await db.Database.MigrateAsync(ct);

        var store = new ConversationStore(db, clock);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.AppendMessageAsync(
                Guid.NewGuid(),
                new ChatMessageAppend(ChatRole.User, "你好"),
                ct));
    }
}
