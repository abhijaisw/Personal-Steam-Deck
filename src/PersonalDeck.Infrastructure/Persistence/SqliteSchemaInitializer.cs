using Microsoft.Data.Sqlite;

namespace PersonalDeck.Infrastructure.Persistence;

public sealed class SqliteConnectionFactory
{
    private readonly string _connectionString;

    public SqliteConnectionFactory(string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new ArgumentException("Connection string cannot be empty.", nameof(connectionString));

        _connectionString = connectionString;
    }

    public SqliteConnection CreateConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }
}

public static class SqliteSchemaInitializer
{
    public static void EnsureInitialized(SqliteConnectionFactory factory)
    {
        using var conn = factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            PRAGMA journal_mode = WAL;
            PRAGMA synchronous = NORMAL;

            CREATE TABLE IF NOT EXISTS profiles (
                profile_id TEXT PRIMARY KEY,
                name TEXT NOT NULL,
                description TEXT NULL,
                rows INTEGER NOT NULL,
                columns INTEGER NOT NULL,
                root_buttons_json TEXT NOT NULL,
                folders_json TEXT NOT NULL,
                sort_order INTEGER NOT NULL,
                version INTEGER NOT NULL,
                updated_utc_ticks INTEGER NOT NULL,
                content_hash TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS actions (
                action_id TEXT PRIMARY KEY,
                display_name TEXT NOT NULL,
                kind INTEGER NOT NULL,
                allowlist_template_id TEXT NOT NULL,
                parameters_json TEXT NULL,
                script_sha256 TEXT NULL,
                cooldown_ms INTEGER NOT NULL,
                macro_steps_json TEXT NULL
            );

            CREATE TABLE IF NOT EXISTS allowlist_entries (
                action_id TEXT PRIMARY KEY,
                display_name TEXT NOT NULL,
                kind INTEGER NOT NULL,
                executable_or_command TEXT NOT NULL,
                allowed_working_directory TEXT NULL,
                expected_sha256 TEXT NULL,
                max_macro_delay_ms INTEGER NOT NULL,
                is_enabled INTEGER NOT NULL
            );

            CREATE TABLE IF NOT EXISTS paired_devices (
                device_id TEXT PRIMARY KEY,
                device_name TEXT NOT NULL,
                public_key_base64 TEXT NOT NULL,
                token_hash_sha256 TEXT NOT NULL UNIQUE,
                paired_utc_ticks INTEGER NOT NULL,
                last_seen_utc_ticks INTEGER NULL,
                is_revoked INTEGER NOT NULL DEFAULT 0
            );

            CREATE TABLE IF NOT EXISTS laptop_hosts (
                host_id TEXT PRIMARY KEY,
                host_name TEXT NOT NULL,
                port INTEGER NOT NULL,
                cert_fingerprint_sha256 TEXT NOT NULL,
                endpoints_json TEXT NOT NULL,
                preferred_transport INTEGER NOT NULL,
                config_version INTEGER NOT NULL,
                config_etag TEXT NULL,
                last_connected_utc_ticks INTEGER NULL
            );

            CREATE TABLE IF NOT EXISTS bundle_metadata (
                id INTEGER PRIMARY KEY CHECK (id = 1),
                config_version INTEGER NOT NULL DEFAULT 0,
                etag TEXT NOT NULL DEFAULT ''
            );

            INSERT OR IGNORE INTO bundle_metadata (id, config_version, etag) VALUES (1, 0, '');
            """;
        cmd.ExecuteNonQuery();
    }
}
