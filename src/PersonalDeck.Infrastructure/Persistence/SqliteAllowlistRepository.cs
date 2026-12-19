using Microsoft.Data.Sqlite;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.Interfaces;

namespace PersonalDeck.Infrastructure.Persistence;

public sealed class SqliteAllowlistRepository : IAllowlistRepository
{
    private readonly SqliteConnectionFactory _factory;

    public SqliteAllowlistRepository(SqliteConnectionFactory factory)
    {
        _factory = factory;
    }

    public Task<IReadOnlyList<AllowlistEntry>> GetAllAsync(CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT action_id, display_name, kind, executable_or_command, allowed_working_directory,
                   expected_sha256, max_macro_delay_ms, is_enabled
            FROM allowlist_entries
            ORDER BY action_id ASC;
            """;

        var list = new List<AllowlistEntry>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(ReadEntry(reader));
        }

        return Task.FromResult<IReadOnlyList<AllowlistEntry>>(list);
    }

    public Task<AllowlistEntry?> GetByActionIdAsync(string actionId, CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT action_id, display_name, kind, executable_or_command, allowed_working_directory,
                   expected_sha256, max_macro_delay_ms, is_enabled
            FROM allowlist_entries
            WHERE action_id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", actionId);

        using var reader = cmd.ExecuteReader();
        return Task.FromResult(reader.Read() ? ReadEntry(reader) : null);
    }

    public Task UpsertAsync(AllowlistEntry entry, CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO allowlist_entries (
                action_id, display_name, kind, executable_or_command, allowed_working_directory,
                expected_sha256, max_macro_delay_ms, is_enabled)
            VALUES (
                $id, $name, $kind, $cmd, $wd, $sha, $maxDelay, $enabled)
            ON CONFLICT(action_id) DO UPDATE SET
                display_name = excluded.display_name,
                kind = excluded.kind,
                executable_or_command = excluded.executable_or_command,
                allowed_working_directory = excluded.allowed_working_directory,
                expected_sha256 = excluded.expected_sha256,
                max_macro_delay_ms = excluded.max_macro_delay_ms,
                is_enabled = excluded.is_enabled;
            """;

        cmd.Parameters.AddWithValue("$id", entry.ActionId);
        cmd.Parameters.AddWithValue("$name", entry.DisplayName);
        cmd.Parameters.AddWithValue("$kind", (int)entry.Kind);
        cmd.Parameters.AddWithValue("$cmd", entry.ExecutableOrCommand);
        cmd.Parameters.AddWithValue("$wd", (object?)entry.AllowedWorkingDirectory ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$sha", (object?)entry.ExpectedSha256 ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$maxDelay", entry.MaxMacroDelayMs);
        cmd.Parameters.AddWithValue("$enabled", entry.IsEnabled ? 1 : 0);
        cmd.ExecuteNonQuery();

        return Task.CompletedTask;
    }

    public Task DeleteAsync(string actionId, CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM allowlist_entries WHERE action_id = $id;";
        cmd.Parameters.AddWithValue("$id", actionId);
        cmd.ExecuteNonQuery();
        return Task.CompletedTask;
    }

    private static AllowlistEntry ReadEntry(SqliteDataReader reader) => new(
        reader.GetString(0),
        reader.GetString(1),
        (ActionKind)reader.GetInt32(2),
        reader.GetString(3),
        reader.IsDBNull(4) ? null : reader.GetString(4),
        reader.IsDBNull(5) ? null : reader.GetString(5),
        reader.GetInt32(6),
        reader.GetInt32(7) == 1);
}
