using Microsoft.Data.Sqlite;

namespace RemoteAi.Core;

public sealed class SqliteAuditLog : IAuditLog, IAsyncDisposable
{
    private readonly SqliteConnection _connection;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _initialized;

    public SqliteAuditLog(string connectionString)
    {
        _connection = new SqliteConnection(connectionString);
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await _connection.OpenAsync(cancellationToken);
            await using var command = _connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE IF NOT EXISTS audit_entries (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    request_id TEXT NOT NULL,
                    app_id TEXT NOT NULL,
                    arguments_json TEXT NOT NULL,
                    decision TEXT NOT NULL,
                    message TEXT NOT NULL,
                    timestamp_utc TEXT NOT NULL
                );
                """;
            await command.ExecuteNonQueryAsync(cancellationToken);
            _initialized = true;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RecordAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        if (!_initialized)
        {
            throw new InvalidOperationException("A auditoria ainda não foi inicializada.");
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var command = _connection.CreateCommand();
            command.CommandText = """
                INSERT INTO audit_entries
                    (request_id, app_id, arguments_json, decision, message, timestamp_utc)
                VALUES
                    ($requestId, $appId, $argumentsJson, $decision, $message, $timestampUtc);
                """;
            command.Parameters.AddWithValue("$requestId", entry.RequestId);
            command.Parameters.AddWithValue("$appId", entry.AppId);
            command.Parameters.AddWithValue("$argumentsJson", entry.ArgumentsJson);
            command.Parameters.AddWithValue("$decision", entry.Decision);
            command.Parameters.AddWithValue("$message", entry.Message);
            command.Parameters.AddWithValue("$timestampUtc", entry.TimestampUtc.ToString("O"));
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _connection.DisposeAsync();
        _gate.Dispose();
    }
}
