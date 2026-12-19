using Microsoft.Data.Sqlite;

namespace JOI.Data;

/// <summary>
/// Owns the SQLite file: connection factory, pragmas, schema migrations
/// (with an automatic backup before any migration) and health checks.
/// </summary>
public sealed class JoiDatabase : IAsyncDisposable
{
    public const int CurrentSchemaVersion = 1;

    private readonly string _dbFilePath;
    private readonly string _backupDirectory;
    private readonly SemaphoreSlim _migrateGate = new(1, 1);
    private bool _migrated;

    public JoiDatabase(string dbFilePath, string? backupDirectory = null)
    {
        _dbFilePath = Path.GetFullPath(dbFilePath);
        _backupDirectory = backupDirectory ?? Path.Combine(Path.GetDirectoryName(_dbFilePath) ?? ".", "backups");
    }

    public string DbFilePath => _dbFilePath;
    public string BackupDirectory => _backupDirectory;

    /// <summary>Connection string tuned for a local desktop app.</summary>
    public string BuildConnectionString()
    {
        var csb = new SqliteConnectionStringBuilder
        {
            DataSource = _dbFilePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            Pooling = true,
            ForeignKeys = true
        };
        return csb.ToString();
    }

    /// <summary>Opens a fresh connection (pooled). Caller disposes it.</summary>
    public SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(BuildConnectionString());
        connection.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA busy_timeout=5000; PRAGMA foreign_keys=ON;";
        cmd.ExecuteNonQuery();
        return connection;
    }

    public async Task<SqliteConnection> OpenConnectionAsync(CancellationToken ct = default)
    {
        var connection = new SqliteConnection(BuildConnectionString());
        await connection.OpenAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA busy_timeout=5000; PRAGMA foreign_keys=ON;";
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        return connection;
    }

    /// <summary>Creates the database file/directory and applies pending migrations (idempotent).</summary>
    public async Task EnsureCreatedAsync(CancellationToken ct = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_dbFilePath)!);
        Directory.CreateDirectory(_backupDirectory);

        if (_migrated) return;
        await _migrateGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_migrated) return;

            await using (var connection = await OpenConnectionAsync(ct).ConfigureAwait(false))
            {
                var version = await GetSchemaVersionAsync(connection, ct).ConfigureAwait(false);
                if (version < CurrentSchemaVersion)
                {
                    if (version > 0)
                    {
                        await BackupAsync(connection, version, ct).ConfigureAwait(false);
                    }
                    await ApplyMigrationAsync(connection, version, CurrentSchemaVersion, ct).ConfigureAwait(false);
                }
                else if (version > CurrentSchemaVersion)
                {
                    throw new InvalidOperationException(
                        $"Database schema v{version} is newer than this application (v{CurrentSchemaVersion}). Update J.O.I.");
                }
            }
            _migrated = true;
        }
        finally
        {
            _migrateGate.Release();
        }
    }

    private static async Task<int> GetSchemaVersionAsync(SqliteConnection connection, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "PRAGMA user_version;";
        var result = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
        return Convert.ToInt32(result);
    }

    /// <summary>File-level backup of the current database before a schema change.</summary>
    public async Task<string> BackupAsync(SqliteConnection connection, int fromVersion, CancellationToken ct = default)
    {
        Directory.CreateDirectory(_backupDirectory);
        var stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
        var target = Path.Combine(_backupDirectory, $"joi-v{fromVersion}-{stamp}.db");
        var n = 1;
        while (File.Exists(target))
        {
            target = Path.Combine(_backupDirectory, $"joi-v{fromVersion}-{stamp}-{n++}.db");
        }

        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = "VACUUM INTO @path;";
            cmd.Parameters.AddWithValue("@path", target);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        await PruneBackupsAsync(10, ct).ConfigureAwait(false);
        return target;
    }

    /// <summary>Keeps only the newest <paramref name="keep"/> backup files.</summary>
    public async Task PruneBackupsAsync(int keep, CancellationToken ct = default)
    {
        if (!Directory.Exists(_backupDirectory)) return;
        var files = Directory.GetFiles(_backupDirectory, "joi-*.db")
            .Select(f => new FileInfo(f))
            .OrderByDescending(f => f.CreationTimeUtc)
            .ToList();
        for (var i = keep; i < files.Count; i++)
        {
            try
            {
                files[i].Delete();
            }
            catch (IOException)
            {
                // Best effort — a locked backup stays until the next run.
            }
            await Task.Yield();
        }
    }

    private static async Task ApplyMigrationAsync(SqliteConnection connection, int from, int to, CancellationToken ct)
    {
        await using var tx = (SqliteTransaction)await connection.BeginTransactionAsync(ct).ConfigureAwait(false);

        for (var v = from + 1; v <= to; v++)
        {
            var sql = Schema.MigrationSql(v);
            await using (var cmd = connection.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = sql;
                await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
            await using (var set = connection.CreateCommand())
            {
                set.Transaction = tx;
                set.CommandText = $"PRAGMA user_version = {v};";
                await set.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
        }

        await tx.CommitAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Quick integrity probe used by the settings/about screen.</summary>
    public async Task<bool> CheckIntegrityAsync(CancellationToken ct = default)
    {
        try
        {
            await using var connection = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = "PRAGMA quick_check;";
            var result = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
            return string.Equals(result as string, "ok", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public ValueTask DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        _migrateGate.Dispose();
        return ValueTask.CompletedTask;
    }
}
