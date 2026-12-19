using System.Globalization;
using JOI.Core.Contracts;
using JOI.Core.Models;
using JOI.Core.Util;

namespace JOI.Data;

/// <summary>SQLite-backed long-term memory persistence with subject-based upsert.</summary>
public sealed class SqliteMemoryStore : IMemoryStore
{
    private readonly JoiDatabase _db;

    public SqliteMemoryStore(JoiDatabase db) => _db = db;

    public async Task UpsertAsync(MemoryEntry entry, CancellationToken ct = default)
    {
        await _db.EnsureCreatedAsync(ct).ConfigureAwait(false);
        entry.UpdatedAt = DateTimeOffset.UtcNow;
        if (string.IsNullOrEmpty(entry.Id)) entry.Id = Guid.NewGuid().ToString("N");
        if (entry.Importance is < 1) entry.Importance = 1;
        if (entry.Importance > 10) entry.Importance = 10;

        await using var connection = await _db.OpenConnectionAsync(ct).ConfigureAwait(false);

        // 1) Same id → update.
        string? existingId = null;
        await using (var find = connection.CreateCommand())
        {
            find.CommandText = "SELECT Id FROM Memories WHERE Id = @id;";
            find.Parameters.AddWithValue("@id", entry.Id);
            var found = await find.ExecuteScalarAsync(ct).ConfigureAwait(false);
            if (found is not null and not DBNull) existingId = found as string;
        }

        // 2) Same category + subject (non-empty) → the newer statement replaces the old one.
        if (existingId is null && !string.IsNullOrWhiteSpace(entry.Subject))
        {
            await using var find = connection.CreateCommand();
            find.CommandText = """
SELECT Id FROM Memories
WHERE Category = @cat AND Subject = @subj AND IsDeleted = 0
ORDER BY UpdatedAt DESC LIMIT 1;
""";
            find.Parameters.AddWithValue("@cat", entry.Category);
            find.Parameters.AddWithValue("@subj", entry.Subject);
            var found = await find.ExecuteScalarAsync(ct).ConfigureAwait(false);
            if (found is not null and not DBNull)
            {
                existingId = found as string;
                entry.Id = existingId!;
            }
        }

        // 3) Exact content duplicate (same normalized key) → touch instead of insert.
        if (existingId is null)
        {
            await using var find = connection.CreateCommand();
            find.CommandText = "SELECT Id FROM Memories WHERE Category = @cat AND Content = @content AND IsDeleted = 0 LIMIT 1;";
            find.Parameters.AddWithValue("@cat", entry.Category);
            find.Parameters.AddWithValue("@content", entry.Content);
            var found = await find.ExecuteScalarAsync(ct).ConfigureAwait(false);
            if (found is not null and not DBNull)
            {
                existingId = found as string;
                entry.Id = existingId!;
            }
        }

        await using var cmd = connection.CreateCommand();
        if (existingId is not null)
        {
            cmd.CommandText = """
UPDATE Memories
SET Category = @cat, Subject = @subj, Content = @content, Importance = @imp,
    UpdatedAt = @updatedAt, SourceConversationId = @src, IsDeleted = 0
WHERE Id = @id;
""";
        }
        else
        {
            cmd.CommandText = """
INSERT INTO Memories (Id, Category, Subject, Content, Importance, CreatedAt, UpdatedAt, SourceConversationId, IsDeleted)
VALUES (@id, @cat, @subj, @content, @imp, @createdAt, @updatedAt, @src, 0);
""";
            cmd.Parameters.AddWithValue("@createdAt", entry.CreatedAt.ToString("O"));
        }

        cmd.Parameters.AddWithValue("@id", entry.Id);
        cmd.Parameters.AddWithValue("@cat", entry.Category);
        cmd.Parameters.AddWithValue("@subj", entry.Subject ?? string.Empty);
        cmd.Parameters.AddWithValue("@content", entry.Content);
        cmd.Parameters.AddWithValue("@imp", entry.Importance);
        cmd.Parameters.AddWithValue("@updatedAt", entry.UpdatedAt.ToString("O"));
        cmd.Parameters.AddWithValue("@src", (object?)entry.SourceConversationId ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<MemoryEntry>> GetAllAsync(CancellationToken ct = default) =>
        await QueryAsync("SELECT Id, Category, Subject, Content, Importance, CreatedAt, UpdatedAt, SourceConversationId, IsDeleted FROM Memories ORDER BY UpdatedAt DESC;", null, ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<MemoryEntry>> GetCandidatesAsync(CancellationToken ct = default) =>
        await QueryAsync("SELECT Id, Category, Subject, Content, Importance, CreatedAt, UpdatedAt, SourceConversationId, IsDeleted FROM Memories WHERE IsDeleted = 0 ORDER BY UpdatedAt DESC;", null, ct).ConfigureAwait(false);

    public async Task DeleteAsync(string memoryId, CancellationToken ct = default)
    {
        await _db.EnsureCreatedAsync(ct).ConfigureAwait(false);
        await using var connection = await _db.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM Memories WHERE Id = @id;";
        cmd.Parameters.AddWithValue("@id", memoryId);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task ClearAsync(CancellationToken ct = default)
    {
        await _db.EnsureCreatedAsync(ct).ConfigureAwait(false);
        await using var connection = await _db.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM Memories;";
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task<int> CountAsync(CancellationToken ct = default)
    {
        await _db.EnsureCreatedAsync(ct).ConfigureAwait(false);
        await using var connection = await _db.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM Memories WHERE IsDeleted = 0;";
        var result = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
        return Convert.ToInt32(result, CultureInfo.InvariantCulture);
    }

    private async Task<IReadOnlyList<MemoryEntry>> QueryAsync(string sql, Action<Microsoft.Data.Sqlite.SqliteCommand>? bind, CancellationToken ct)
    {
        await _db.EnsureCreatedAsync(ct).ConfigureAwait(false);
        await using var connection = await _db.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        bind?.Invoke(cmd);
        var result = new List<MemoryEntry>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            result.Add(new MemoryEntry
            {
                Id = reader.GetString(0),
                Category = reader.GetString(1),
                Subject = reader.GetString(2),
                Content = reader.GetString(3),
                Importance = reader.GetInt32(4),
                CreatedAt = DateTimeOffset.Parse(reader.GetString(5), CultureInfo.InvariantCulture),
                UpdatedAt = DateTimeOffset.Parse(reader.GetString(6), CultureInfo.InvariantCulture),
                SourceConversationId = reader.IsDBNull(7) ? null : reader.GetString(7),
                IsDeleted = reader.GetInt32(8) != 0
            });
        }
        return result;
    }
}
