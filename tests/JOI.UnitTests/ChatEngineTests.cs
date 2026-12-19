using JOI.AI;
using JOI.Core.Contracts;
using JOI.Core.Models;
using JOI.Core.Personality;
using JOI.Data;
using JOI.Infrastructure.Services;
using JOI.Memory;
using JOI.TestKit;
using Microsoft.Extensions.Logging.Abstractions;

namespace JOI.UnitTests;

public sealed class ChatEngineTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"joi-engine-{Guid.NewGuid():N}.db");

    public void Dispose()
    {
        try { File.Delete(_dbPath); } catch { }
        try { File.Delete(_dbPath + "-wal"); } catch { }
        try { File.Delete(_dbPath + "-shm"); } catch { }
    }

    private (ChatEngine Engine, SqliteConversationStore Conv, FakeNimHandler Http) CreateEngine()
    {
        var db = new JoiDatabase(_dbPath);
        var conv = new SqliteConversationStore(db);
        var memStore = new SqliteMemoryStore(db);
        var summaries = new SqliteSummaryStore(db);
        var http = new FakeNimHandler();
        var nim = new NimOptions { ApiKey = "test-key", ModelId = "test/model" };
        var ai = new NimChatClient(nim, http);
        var pipe = new MemoryPipeline(memStore, summaries, conv, ai, NullLogger<MemoryPipeline>.Instance);
        var summarizer = new ConversationSummarizer(summaries, conv, ai, NullLogger<ConversationSummarizer>.Instance);
        var engine = new ChatEngine(
            conv, pipe, summarizer, ai,
            new ChatRequestBuilder(nim),
            new PersonalityPromptBuilder(),
            NullLogger<ChatEngine>.Instance);
        return (engine, conv, http);
    }

    [Test]
    public async Task Streams_reply_and_persists_both_messages()
    {
        var (engine, conv, http) = CreateEngine();
        var c = await conv.CreateAsync("chat");
        http.EnqueueSse(
            """{"choices":[{"delta":{"content":"Hello "}}]}""",
            """{"choices":[{"delta":{"content":"there!"}}]}""");

        var deltas = new List<string>();
        await foreach (var d in engine.StreamReplyAsync(c.Id, "Hi JOI")) deltas.Add(d);

        Assert.Equal(2, deltas.Count);
        Assert.Equal("Hello there!", string.Concat(deltas));

        var msgs = await conv.GetMessagesAsync(c.Id);
        Assert.Equal(2, msgs.Count, "user + assistant");
        Assert.Equal(Role.User, msgs[0].Role);
        Assert.Equal("Hi JOI", msgs[0].Content);
        Assert.Equal(Role.Assistant, msgs[1].Role);
        Assert.Equal("Hello there!", msgs[1].Content);
        Assert.Equal(2, http.CallCount, "stream call + post-turn memory extraction");
    }

    [Test]
    public async Task Request_contains_system_prompt_and_history()
    {
        var (engine, conv, http) = CreateEngine();
        var c = await conv.CreateAsync("chat");
        await conv.AddMessageAsync(ChatMessage.User(c.Id, "earlier question"));
        await conv.AddMessageAsync(ChatMessage.Assistant(c.Id, "earlier answer"));
        http.EnqueueSse("""{"choices":[{"delta":{"content":"ok"}}]}""");

        await foreach (var _ in engine.StreamReplyAsync(c.Id, "new question")) { }

        Assert.True(http.RequestBodies.Count >= 1, "at least the chat request");
        var body = http.RequestBodies[0];
        Assert.Contains("system", body);
        Assert.Contains("earlier question", body);
        Assert.Contains("new question", body);
        Assert.Contains("JOI", body, "personality present");
    }

    [Test]
    public async Task Post_turn_work_runs_after_completion()
    {
        var (engine, conv, http) = CreateEngine();
        var c = await conv.CreateAsync("chat");
        // 1) reply stream, 2) memory extraction (post-turn), 3) possible summary refresh
        http.EnqueueSse("""{"choices":[{"delta":{"content":"noted!"}}]}""");
        http.EnqueueSse("""{"choices":[{"delta":{"content":"[{\"category\":\"fact\",\"subject\":\"city\",\"content\":\"User lives in Tashkent\",\"importance\":8}]"}}]}""");

        await foreach (var _ in engine.StreamReplyAsync(c.Id, "I live in Tashkent")) { }

        // Post-turn runs inside the finally — wait for it via a second short poll.
        for (var i = 0; i < 50 && http.CallCount < 2; i++) await Task.Delay(20);
        Assert.True(http.CallCount >= 2, $"post-turn ingestion ran (calls={http.CallCount})");
    }

    [Test]
    public async Task Stop_keeps_partial_text()
    {
        var (engine, conv, http) = CreateEngine();
        var c = await conv.CreateAsync("chat");
        http.EnqueueSse(
            """{"choices":[{"delta":{"content":"partial "}}]}""",
            """{"choices":[{"delta":{"content":"reply"}}]}""");

        var seen = new List<string>();
        try
        {
            await foreach (var d in engine.StreamReplyAsync(c.Id, "start"))
            {
                seen.Add(d);
                engine.Stop(); // cancel after first delta
            }
        }
        catch (OperationCanceledException)
        {
            // Expected: Stop() cancels the in-flight stream.
        }

        Assert.Equal(1, seen.Count, "stopped after first delta");
        var msgs = await conv.GetMessagesAsync(c.Id);
        Assert.Equal(2, msgs.Count, "both messages persisted");
        Assert.Equal("partial ", msgs[1].Content, "partial assistant text kept");
    }

    [Test]
    public async Task Empty_message_is_rejected()
    {
        var (engine, conv, _) = CreateEngine();
        var c = await conv.CreateAsync("chat");
        await Assert.ThrowsAsync<ArgumentException>(async () =>
        {
            await foreach (var _ in engine.StreamReplyAsync(c.Id, "   ")) { }
        });
    }
}
