using Microsoft.Data.Sqlite;
using RemoteAi.Core;
using Xunit;

namespace RemoteAi.Core.Tests;

public sealed class SqliteAuditLogTests
{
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
