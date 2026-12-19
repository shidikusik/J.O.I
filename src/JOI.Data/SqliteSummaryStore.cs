using System.Globalization;
using JOI.Core.Contracts;
using JOI.Core.Models;

namespace JOI.Data;

/// <summary>Conversation summaries (SQLite).</summary>
public sealed class SqliteSummaryStore : ISummaryStore
{
    private readonly JoiDatabase _db;

    public SqliteSummaryStore(JoiDatabase db) => _db = db;

    public async Task<ConversationSummary?> GetAsync(string conversationId, CancellationToken ct = default)
    {
        await _db.EnsureCreatedAsync(ct).ConfigureAwait(false);
        await using var connection = await _db.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT ConversationId, Summary, UpdatedAt, TokenEstimate FROM ConversationSummaries WHERE ConversationId = @id;";
        cmd.Parameters.AddWithValue("@id", conversationId);
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (!await reader.ReadAsync(ct).ConfigureAwait(false)) return null;
        return new ConversationSummary
        {
            ConversationId = reader.GetString(0),
            Summary = reader.GetString(1),
            UpdatedAt = DateTimeOffset.Parse(reader.GetString(2), CultureInfo.InvariantCulture),
            TokenEstimate = reader.GetInt32(3)
        };
    }

    public async Task UpsertAsync(ConversationSummary summary, CancellationToken ct = default)
    {
        await _db.EnsureCreatedAsync(ct).ConfigureAwait(false);
        await using var connection = await _db.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
INSERT INTO ConversationSummaries (ConversationId, Summary, UpdatedAt, TokenEstimate)
VALUES (@id, @summary, @now, @tokens)
ON CONFLICT(ConversationId) DO UPDATE SET
    Summary = excluded.Summary, UpdatedAt = excluded.UpdatedAt, TokenEstimate = excluded.TokenEstimate;
""";
        cmd.Parameters.AddWithValue("@id", summary.ConversationId);
        cmd.Parameters.AddWithValue("@summary", summary.Summary);
        cmd.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("@tokens", summary.TokenEstimate);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task DeleteAsync(string conversationId, CancellationToken ct = default)
    {
        await _db.EnsureCreatedAsync(ct).ConfigureAwait(false);
        await using var connection = await _db.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM ConversationSummaries WHERE ConversationId = @id;";
        cmd.Parameters.AddWithValue("@id", conversationId);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }
}
