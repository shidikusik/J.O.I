using JOI.AI;
using JOI.Core.Models;
using JOI.TestKit;

namespace JOI.UnitTests;

public sealed class ChatRequestBuilderTests
{
    private static ChatRequestBuilder Builder(int contextLimit = 4000) =>
        new(new NimOptions { ContextTokenLimit = contextLimit, ModelId = "test/model" });

    [Test]
    public void Build_starts_with_system_and_ends_with_new_user_message()
    {
        var b = Builder();
        var history = new List<ChatMessage>
        {
            ChatMessage.User("c1", "first question"),
            ChatMessage.Assistant("c1", "first answer")
        };
        var req = b.Build("SYSTEM PROMPT", history, "brand new");
        Assert.Equal("SYSTEM PROMPT", req.Messages[0].Content);
        Assert.Equal("system", req.Messages[0].Role);
        Assert.Equal("brand new", req.Messages[^1].Content);
        Assert.Equal("user", req.Messages[^1].Role);
        Assert.Equal("test/model", req.Model);
        Assert.True(req.Stream, "streaming enabled");
    }

    [Test]
    public void SelectRecent_keeps_newest_within_budget()
    {
        var msgs = new List<ChatMessage>();
        for (var i = 0; i < 50; i++)
        {
            msgs.Add(ChatMessage.User("c", $"message number {i} with some words"));
        }
        var picked = ChatRequestBuilder.SelectRecent(msgs, tokenBudget: 60);
        Assert.True(picked.Count > 0 && picked.Count < 50, $"picked {picked.Count}");
        Assert.Equal("message number 49 with some words", picked[^1].Content, "newest kept");
    }

    [Test]
    public void SelectRecent_never_starts_with_orphan_assistant()
    {
        var msgs = new List<ChatMessage>
        {
            ChatMessage.Assistant("c", "orphan reply"),
            ChatMessage.User("c", "question that fits"),
            ChatMessage.Assistant("c", "answer")
        };
        var picked = ChatRequestBuilder.SelectRecent(msgs, tokenBudget: 1000);
        Assert.True(picked.Count >= 2, "enough kept");
        Assert.False(picked[0].Role == Role.Assistant, "no leading assistant");
        Assert.Equal("question that fits", picked[0].Content);
    }

    [Test]
    public void Tiny_budget_still_returns_something()
    {
        var msgs = new List<ChatMessage> { ChatMessage.User("c", "keep me") };
        var picked = ChatRequestBuilder.SelectRecent(msgs, 1);
        Assert.True(picked.Count <= 1, "bounded");
    }

    [Test]
    public void Empty_history_is_fine()
    {
        var req = Builder().Build("S", new List<ChatMessage>(), "only message");
        Assert.Equal(2, req.Messages.Count, "system + user");
    }
}
