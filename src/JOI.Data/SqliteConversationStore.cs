using System.Globalization;
using JOI.Core.Contracts;
using JOI.Core.Models;
using Microsoft.Data.Sqlite;

namespace JOI.Data;

/// <summary>SQLite-backed conversation + message persistence.</summary>
public sealed class SqliteConversationStore : IConversationStore
{
    private readonly JoiDatabase _db;

    public SqliteConversationStore(JoiDatabase db) => _db = db;

    public async Task<Conversation> CreateAsync(string? title = null, CancellationToken ct = default)
    {
        var conversation = Conversation.Create(title);
        await _db.EnsureCreatedAsync(ct).ConfigureAwait(false);
        await using var connection = await _db.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
INSERT INTO Conversations (Id, Title, CreatedAt, UpdatedAt, LastMessageAt, MessageCount)
VALUES (@id, @title, @createdAt, @updatedAt, NULL, 0);
""";
        cmd.Parameters.AddWithValue("@id", conversation.Id);
        cmd.Parameters.AddWithValue("@title", conversation.Title);
        cmd.Parameters.AddWithValue("@createdAt", conversation.CreatedAt.ToString("O"));
        cmd.Parameters.AddWithValue("@updatedAt", conversation.UpdatedAt.ToString("O"));
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        return conversation;
    }

    public async Task<Conversation?> GetAsync(string conversationId, CancellationToken ct = default)
    {
        await _db.EnsureCreatedAsync(ct).ConfigureAwait(false);
        await using var connection = await _db.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT Id, Title, CreatedAt, UpdatedAt, LastMessageAt, MessageCount FROM Conversations WHERE Id = @id;";
        cmd.Parameters.AddWithValue("@id", conversationId);
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        return await reader.ReadAsync(ct).ConfigureAwait(false) ? Read(reader) : null;
    }

    public async Task<IReadOnlyList<Conversation>> ListAsync(CancellationToken ct = default)
    {
        await _db.EnsureCreatedAsync(ct).ConfigureAwait(false);
        await using var connection = await _db.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
SELECT Id, Title, CreatedAt, UpdatedAt, LastMessageAt, MessageCount
FROM Conversations
ORDER BY COALESCE(LastMessageAt, UpdatedAt) DESC;
""";
        var result = new List<Conversation>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            result.Add(Read(reader));
        }
        return result;
    }

    public async Task RenameAsync(string conversationId, string title, CancellationToken ct = default)
    {
        await _db.EnsureCreatedAsync(ct).ConfigureAwait(false);
        await using var connection = await _db.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "UPDATE Conversations SET Title = @title, UpdatedAt = @now WHERE Id = @id;";
        cmd.Parameters.AddWithValue("@title", string.IsNullOrWhiteSpace(title) ? "New conversation" : title.Trim());
        cmd.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("@id", conversationId);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task DeleteAsync(string conversationId, CancellationToken ct = default)
    {
        await _db.EnsureCreatedAsync(ct).ConfigureAwait(false);
        await using var connection = await _db.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var tx = (SqliteTransaction)await connection.BeginTransactionAsync(ct).ConfigureAwait(false);

        await using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "DELETE FROM Messages WHERE ConversationId = @id;";
            cmd.Parameters.AddWithValue("@id", conversationId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
        await using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "DELETE FROM ConversationSummaries WHERE ConversationId = @id;";
            cmd.Parameters.AddWithValue("@id", conversationId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
        await using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "DELETE FROM Conversations WHERE Id = @id;";
            cmd.Parameters.AddWithValue("@id", conversationId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
        await tx.CommitAsync(ct).ConfigureAwait(false);
    }

    public async Task AddMessageAsync(ChatMessage message, CancellationToken ct = default)
    {
        await _db.EnsureCreatedAsync(ct).ConfigureAwait(false);
        await using var connection = await _db.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var tx = (SqliteTransaction)await connection.BeginTransactionAsync(ct).ConfigureAwait(false);

        await using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
INSERT INTO Messages (Id, ConversationId, Role, Content, CreatedAt, TokenEstimate)
VALUES (@id, @conv, @role, @content, @createdAt, @tokens);
""";
            cmd.Parameters.AddWithValue("@id", message.Id);
            cmd.Parameters.AddWithValue("@conv", message.ConversationId);
            cmd.Parameters.AddWithValue("@role", (int)message.Role);
            cmd.Parameters.AddWithValue("@content", message.Content);
            cmd.Parameters.AddWithValue("@createdAt", message.CreatedAt.ToString("O"));
            cmd.Parameters.AddWithValue("@tokens", message.TokenEstimate);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        await using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
UPDATE Conversations
SET MessageCount = MessageCount + 1,
    LastMessageAt = @now,
    UpdatedAt = @now
WHERE Id = @id;
""";
            cmd.Parameters.AddWithValue("@now", message.CreatedAt.ToString("O"));
            cmd.Parameters.AddWithValue("@id", message.ConversationId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        await tx.CommitAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ChatMessage>> GetMessagesAsync(string conversationId, CancellationToken ct = default)
    {
        await _db.EnsureCreatedAsync(ct).ConfigureAwait(false);
        await using var connection = await _db.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
SELECT Id, ConversationId, Role, Content, CreatedAt, TokenEstimate
FROM Messages
WHERE ConversationId = @conv
ORDER BY CreatedAt ASC, rowid ASC;
""";
        cmd.Parameters.AddWithValue("@conv", conversationId);
        var result = new List<ChatMessage>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            result.Add(new ChatMessage
            {
                Id = reader.GetString(0),
                ConversationId = reader.GetString(1),
                Role = (Role)reader.GetInt32(2),
                Content = reader.GetString(3),
                CreatedAt = DateTimeOffset.Parse(reader.GetString(4), CultureInfo.InvariantCulture),
                TokenEstimate = reader.GetInt32(5)
            });
        }
        return result;
    }

    public async Task UpdateMessageAsync(ChatMessage message, CancellationToken ct = default)
    {
        await _db.EnsureCreatedAsync(ct).ConfigureAwait(false);
        await using var connection = await _db.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "UPDATE Messages SET Content = @content, TokenEstimate = @tokens WHERE Id = @id;";
        cmd.Parameters.AddWithValue("@content", message.Content);
        cmd.Parameters.AddWithValue("@tokens", message.TokenEstimate);
        cmd.Parameters.AddWithValue("@id", message.Id);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Conversation>> SearchAsync(string query, CancellationToken ct = default)
    {
        var q = "%" + EscapeLike(query.Trim()) + "%";
        await _db.EnsureCreatedAsync(ct).ConfigureAwait(false);
        await using var connection = await _db.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
SELECT DISTINCT c.Id, c.Title, c.CreatedAt, c.UpdatedAt, c.LastMessageAt, c.MessageCount
FROM Conversations c
LEFT JOIN Messages m ON m.ConversationId = c.Id
WHERE c.Title LIKE @q ESCAPE '\' OR m.Content LIKE @q ESCAPE '\'
ORDER BY COALESCE(c.LastMessageAt, c.UpdatedAt) DESC
LIMIT 100;
""";
        cmd.Parameters.AddWithValue("@q", q);
        var result = new List<Conversation>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            result.Add(Read(reader));
        }
        return result;
    }

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    private static Conversation Read(SqliteDataReader reader) => new()
    {
        Id = reader.GetString(0),
        Title = reader.GetString(1),
        CreatedAt = DateTimeOffset.Parse(reader.GetString(2), CultureInfo.InvariantCulture),
        UpdatedAt = DateTimeOffset.Parse(reader.GetString(3), CultureInfo.InvariantCulture),
        LastMessageAt = reader.IsDBNull(4)
            ? null
            : DateTimeOffset.Parse(reader.GetString(4), CultureInfo.InvariantCulture),
        MessageCount = reader.GetInt32(5)
    };
}
