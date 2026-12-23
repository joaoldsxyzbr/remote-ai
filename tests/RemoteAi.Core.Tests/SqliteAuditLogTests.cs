using Microsoft.Data.Sqlite;
using RemoteAi.Core;
using Xunit;

namespace RemoteAi.Core.Tests;

public sealed class SqliteAuditLogTests
{
    [Fact]
    public async Task RemovesExpiredEntries()
    {
        var path = Path.Combine(Path.GetTempPath(), $"remote-ai-{Guid.NewGuid():N}.db");
        try
        {
            var audit = new SqliteAuditLog($"Data Source={path}");
            await audit.InitializeAsync();
            await audit.RecordAsync(
                new AuditEntry("old", "notepad", "[]", "Succeeded", "antigo", DateTimeOffset.UtcNow.AddDays(-91)),
                CancellationToken.None);
            await audit.RecordAsync(
                new AuditEntry("current", "notepad", "[]", "Succeeded", "atual", DateTimeOffset.UtcNow),
                CancellationToken.None);
            await audit.DisposeAsync();

            await using var connection = new SqliteConnection($"Data Source={path}");
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT request_id FROM audit_entries;";
            var id = (string?)await command.ExecuteScalarAsync();

            Assert.Equal("current", id);
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    [Fact]
    public async Task EnforcesEntryLimit()
    {
        var path = Path.Combine(Path.GetTempPath(), $"remote-ai-{Guid.NewGuid():N}.db");
        try
        {
            var audit = new SqliteAuditLog($"Data Source={path}", maxEntries: 2);
            await audit.InitializeAsync();
            foreach (var id in new[] { "req-1", "req-2", "req-3" })
            {
                await audit.RecordAsync(
                    new AuditEntry(id, "notepad", "[]", "Succeeded", "teste", DateTimeOffset.UtcNow),
                    CancellationToken.None);
            }
            await audit.DisposeAsync();

            await using var connection = new SqliteConnection($"Data Source={path}");
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT request_id FROM audit_entries ORDER BY id;";
            await using var reader = await command.ExecuteReaderAsync();
            var ids = new List<string>();
            while (await reader.ReadAsync())
            {
                ids.Add(reader.GetString(0));
            }

            Assert.Equal(new[] { "req-2", "req-3" }, ids);
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    [Fact]
    public async Task PersistsAuditEntry()
    {
        var path = Path.Combine(Path.GetTempPath(), $"remote-ai-{Guid.NewGuid():N}.db");
        try
        {
            var audit = new SqliteAuditLog($"Data Source={path}");
            await audit.InitializeAsync();
            await audit.RecordAsync(
                new AuditEntry("req-1", "notepad", "[]", "Succeeded", "Aplicativo aberto.", DateTimeOffset.UtcNow),
                CancellationToken.None);
            await audit.DisposeAsync();

            await using var connection = new SqliteConnection($"Data Source={path}");
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM audit_entries;";
            var count = Convert.ToInt32(await command.ExecuteScalarAsync());

            Assert.Equal(1, count);
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }
}
