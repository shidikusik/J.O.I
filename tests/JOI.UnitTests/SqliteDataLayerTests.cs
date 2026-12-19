using JOI.Core.Models;
using JOI.Data;
using JOI.TestKit;

namespace JOI.UnitTests;

public sealed class SqliteDataLayerTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"joi-tests-{Guid.NewGuid():N}.db");
    private JoiDatabase CreateDb() => new(_dbPath);

    public void Dispose()
    {
        try { File.Delete(_dbPath); } catch { /* temp file */ }
        try { File.Delete(_dbPath + "-wal"); } catch { }
        try { File.Delete(_dbPath + "-shm"); } catch { }
    }

    [Test]
    public async Task Conversations_crud_and_counters()
    {
        await using var db = CreateDb();
        var store = new SqliteConversationStore(db);
        var conv = await store.CreateAsync("Hello");
        await store.AddMessageAsync(ChatMessage.User(conv.Id, "hi"));
        await store.AddMessageAsync(ChatMessage.Assistant(conv.Id, "hello!"));

        var reloaded = await store.GetAsync(conv.Id);
        Assert.NotNull(reloaded);
        Assert.Equal(2, reloaded!.MessageCount);
        Assert.Equal("Hello", reloaded.Title);

        var msgs = await store.GetMessagesAsync(conv.Id);
        Assert.Equal(2, msgs.Count);
        Assert.Equal(Role.User, msgs[0].Role);

        await store.RenameAsync(conv.Id, "Renamed");
        Assert.Equal("Renamed", (await store.GetAsync(conv.Id))!.Title);

        await store.DeleteAsync(conv.Id);
        Assert.True(await store.GetAsync(conv.Id) is null, "deleted");
        Assert.Equal(0, (await store.GetMessagesAsync(conv.Id)).Count, "cascade");
    }

    [Test]
    public async Task Search_matches_title_and_content()
    {
        await using var db = CreateDb();
        var store = new SqliteConversationStore(db);
        var conv = await store.CreateAsync("Gardening tips");
        await store.AddMessageAsync(ChatMessage.User(conv.Id, "my tomato plants are wilting"));

        Assert.Equal(1, (await store.SearchAsync("Gardening")).Count);
        Assert.Equal(1, (await store.SearchAsync("tomato")).Count);
        Assert.Equal(0, (await store.SearchAsync("spaceship")).Count);
    }

    [Test]
    public async Task Memory_subject_correction_wins()
    {
        await using var db = CreateDb();
        var store = new SqliteMemoryStore(db);

        await store.UpsertAsync(new MemoryEntry
        {
            Id = "m1", Category = MemoryCategory.Preference, Subject = "tea",
            Content = "Prefers green tea", Importance = 6,
            CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
        });
        await store.UpsertAsync(new MemoryEntry
        {
            Id = "m2", Category = MemoryCategory.Preference, Subject = "tea",
            Content = "Prefers black tea now", Importance = 7,
            CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
        });

        var all = await store.GetAllAsync();
        Assert.Equal(1, all.Count, "same subject replaces");
        Assert.Contains("black tea", all[0].Content);
        Assert.Equal(1, await store.CountAsync(), "only one memory for the subject");
    }

    [Test]
    public async Task Settings_and_summaries_roundtrip()
    {
        await using var db = CreateDb();
        var settings = new SqliteSettingsStore(db);
        await settings.SetAsync("k", "v1");
        await settings.SetAsync("k", "v2");
        Assert.Equal("v2", await settings.GetAsync("k"));
        await settings.RemoveAsync("k");
        Assert.True(await settings.GetAsync("k") is null, "removed");

        var conv = new SqliteConversationStore(db);
        var c = await conv.CreateAsync("t");
        var sums = new SqliteSummaryStore(db);
        await sums.UpsertAsync(new ConversationSummary
        {
            ConversationId = c.Id, Summary = "s1", UpdatedAt = DateTimeOffset.UtcNow, TokenEstimate = 3
        });
        await sums.UpsertAsync(new ConversationSummary
        {
            ConversationId = c.Id, Summary = "s2", UpdatedAt = DateTimeOffset.UtcNow, TokenEstimate = 4
        });
        var s = await sums.GetAsync(c.Id);
        Assert.Equal("s2", s!.Summary);
        Assert.Equal(4, s.TokenEstimate);
    }

    [Test]
    public async Task Migrations_are_idempotent_and_db_is_healthy()
    {
        await using var db = CreateDb();
        await db.EnsureCreatedAsync();
        await db.EnsureCreatedAsync();
        Assert.True(await db.CheckIntegrityAsync(), "integrity");
        Assert.Equal(JoiDatabase.CurrentSchemaVersion, await ReadUserVersion(db));
    }

    [Test]
    public async Task Second_database_also_initializes()
    {
        var path2 = Path.Combine(Path.GetTempPath(), $"joi-tests2-{Guid.NewGuid():N}.db");
        await using var db2 = new JoiDatabase(path2);
        await db2.EnsureCreatedAsync();
        Assert.True(await db2.CheckIntegrityAsync(), "integrity 2");
        File.Delete(path2);
    }

    private static async Task<int> ReadUserVersion(JoiDatabase db)
    {
        await using var conn = await db.OpenConnectionAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }
}
