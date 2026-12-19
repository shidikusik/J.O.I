using System.Globalization;
using JOI.Core.Contracts;
using Microsoft.Data.Sqlite;

namespace JOI.Data;

/// <summary>Key-value application settings in SQLite (AppSettings table).</summary>
public sealed class SqliteSettingsStore : ISettingsStore
{
    private readonly JoiDatabase _db;

    public SqliteSettingsStore(JoiDatabase db) => _db = db;

    public async Task<string?> GetAsync(string key, CancellationToken ct = default)
    {
        await _db.EnsureCreatedAsync(ct).ConfigureAwait(false);
        await using var connection = await _db.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT Value FROM AppSettings WHERE Key = @key;";
        cmd.Parameters.AddWithValue("@key", key);
        var result = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
        return result is null or DBNull ? null : result as string;
    }

    public async Task SetAsync(string key, string value, CancellationToken ct = default)
    {
        await _db.EnsureCreatedAsync(ct).ConfigureAwait(false);
        await using var connection = await _db.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
INSERT INTO AppSettings (Key, Value, UpdatedAt) VALUES (@key, @value, @now)
ON CONFLICT(Key) DO UPDATE SET Value = excluded.Value, UpdatedAt = excluded.UpdatedAt;
""";
        cmd.Parameters.AddWithValue("@key", key);
        cmd.Parameters.AddWithValue("@value", value);
        cmd.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToString("O"));
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task RemoveAsync(string key, CancellationToken ct = default)
    {
        await _db.EnsureCreatedAsync(ct).ConfigureAwait(false);
        await using var connection = await _db.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM AppSettings WHERE Key = @key;";
        cmd.Parameters.AddWithValue("@key", key);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<string, string>> GetAllAsync(CancellationToken ct = default)
    {
        await _db.EnsureCreatedAsync(ct).ConfigureAwait(false);
        await using var connection = await _db.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT Key, Value FROM AppSettings;";
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            result[reader.GetString(0)] = reader.GetString(1);
        }
        return result;
    }
}
