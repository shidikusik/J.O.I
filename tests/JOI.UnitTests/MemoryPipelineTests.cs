using JOI.AI;
using JOI.Core.Models;
using JOI.Data;
using JOI.Memory;
using JOI.TestKit;
using Microsoft.Extensions.Logging.Abstractions;

namespace JOI.UnitTests;

public sealed class MemoryPipelineTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"joi-pipe-{Guid.NewGuid():N}.db");

    public void Dispose()
    {
        try { File.Delete(_dbPath); } catch { }
        try { File.Delete(_dbPath + "-wal"); } catch { }
        try { File.Delete(_dbPath + "-shm"); } catch { }
    }

    private (MemoryPipeline Pipe, SqliteMemoryStore Store, FakeNimHandler Http) CreatePipeline()
    {
        var db = new JoiDatabase(_dbPath);
        var store = new SqliteMemoryStore(db);
        var summaries = new SqliteSummaryStore(db);
        var conversations = new SqliteConversationStore(db);
        var http = new FakeNimHandler();
        var nim = new NimOptions { ApiKey = "test-key", ModelId = "test/model" };
        var ai = new NimChatClient(nim, http);
        var pipe = new MemoryPipeline(store, summaries, conversations, ai, NullLogger<MemoryPipeline>.Instance);
        return (pipe, store, http);
    }

    [Test]
    public async Task Ingest_without_api_key_is_a_noop()
    {
        var db = new JoiDatabase(_dbPath);
        var store = new SqliteMemoryStore(db);
        var summaries = new SqliteSummaryStore(db);
        var conversations = new SqliteConversationStore(db);
        var http = new FakeNimHandler();
        var ai = new NimChatClient(new NimOptions { ApiKey = "" }, http);
        var pipe = new MemoryPipeline(store, summaries, conversations, ai, NullLogger<MemoryPipeline>.Instance);

        await pipe.IngestAsync("c1", [ChatMessage.User("c1", "I love hiking")]);
        Assert.Equal(0, await store.CountAsync());
        Assert.Equal(0, http.CallCount, "no API calls without a key");
    }

    [Test]
    public async Task Ingest_extracts_and_stores_memories()
    {
        var (pipe, store, http) = CreatePipeline();
        http.EnqueueSse("""{"choices":[{"delta":{"content":"[{\"category\":\"preference\",\"subject\":\"hiking\",\"content\":\"User loves hiking\",\"importance\":8}]"}}]}""");

        await pipe.IngestAsync("c1", [ChatMessage.User("c1", "I love hiking on weekends")]);

        var all = await store.GetAllAsync();
        Assert.Equal(1, all.Count, "one memory stored");
        Assert.Equal("preference", all[0].Category);
        Assert.Equal("hiking", all[0].Subject);
        Assert.Contains("hiking", all[0].Content);
        Assert.Equal(1, http.CallCount, "one extraction call");
    }

    [Test]
    public async Task Ingest_correction_replaces_same_subject()
    {
        var (pipe, store, http) = CreatePipeline();
        http.EnqueueSse("""{"choices":[{"delta":{"content":"[{\"category\":\"preference\",\"subject\":\"hiking\",\"content\":\"User stopped hiking\",\"importance\":6}]"}}]}""");
        await pipe.IngestAsync("c1", [ChatMessage.User("c1", "I quit hiking")]);
        Assert.Equal(1, await store.CountAsync());

        http.EnqueueSse("""{"choices":[{"delta":{"content":"[{\"category\":\"preference\",\"subject\":\"hiking\",\"content\":\"User resumed hiking\",\"importance\":7}]"}}]}""");
        await pipe.IngestAsync("c2", [ChatMessage.User("c2", "I am hiking again")]);

        var all = await store.GetAllAsync();
        Assert.Equal(1, all.Count, "still one — subject correction");
        Assert.Contains("resumed", all[0].Content);
    }

    [Test]
    public async Task Ingest_drops_exact_duplicates()
    {
        var (pipe, store, http) = CreatePipeline();
        var payload = """{"choices":[{"delta":{"content":"[{\"category\":\"fact\",\"subject\":\"city\",\"content\":\"Lives in Tashkent\",\"importance\":7}]"}}]}""";
        http.EnqueueSse(payload);
        await pipe.IngestAsync("c1", [ChatMessage.User("c1", "I live in Tashkent")]);
        http.EnqueueSse(payload);
        await pipe.IngestAsync("c1", [ChatMessage.User("c1", "I live in Tashkent")]);

        Assert.Equal(1, await store.CountAsync(), "duplicate not stored twice");
        Assert.Equal(2, http.CallCount, "both extractions ran (dedup happens after)");
    }

    [Test]
    public async Task Retrieve_uses_store_and_respects_budget()
    {
        var (pipe, store, _) = CreatePipeline();
        for (var i = 0; i < 10; i++)
        {
            await store.UpsertAsync(new MemoryEntry
            {
                Id = $"m{i}", Category = MemoryCategory.Fact, Subject = $"s{i}",
                Content = $"Fact number {i} about topic", Importance = 9,
                CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
            });
        }
        var got = await pipe.RetrieveAsync("topic", maxCount: 3, charBudget: 100000);
        Assert.Equal(3, got.Count);
    }

    [Test]
    public async Task Ingest_handles_malformed_ai_output_gracefully()
    {
        var (pipe, store, http) = CreatePipeline();
        http.EnqueueSse("""{"choices":[{"delta":{"content":"I could not produce JSON, sorry."}}]}""");
        await pipe.IngestAsync("c1", [ChatMessage.User("c1", "hello")]);
        Assert.Equal(0, await store.CountAsync(), "nothing stored from garbage");
    }
}
