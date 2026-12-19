using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using PersonalDeck.Application.Profiles;
using PersonalDeck.Contracts.Profiles;
using PersonalDeck.Contracts.Serialization;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Interfaces;
using PersonalDeck.Core.ValueObjects;

namespace PersonalDeck.Infrastructure.Persistence;

public sealed class SqliteProfileRepository : IProfileRepository
{
    private readonly SqliteConnectionFactory _factory;

    public SqliteProfileRepository(SqliteConnectionFactory factory)
    {
        _factory = factory;
    }

    public Task<IReadOnlyList<DeckProfile>> GetAllAsync(CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT profile_id, name, description, rows, columns, root_buttons_json, folders_json,
                   sort_order, version, updated_utc_ticks, content_hash
            FROM profiles
            ORDER BY sort_order ASC, name ASC;
            """;

        var list = new List<DeckProfile>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(ReadProfile(reader));
        }

        return Task.FromResult<IReadOnlyList<DeckProfile>>(list);
    }

    public Task<DeckProfile?> GetByIdAsync(string profileId, CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT profile_id, name, description, rows, columns, root_buttons_json, folders_json,
                   sort_order, version, updated_utc_ticks, content_hash
            FROM profiles
            WHERE profile_id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", profileId);

        using var reader = cmd.ExecuteReader();
        return Task.FromResult(reader.Read() ? ReadProfile(reader) : null);
    }

    public Task UpsertAsync(DeckProfile profile, CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var tx = conn.BeginTransaction();

        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO profiles (
                    profile_id, name, description, rows, columns, root_buttons_json, folders_json,
                    sort_order, version, updated_utc_ticks, content_hash)
                VALUES (
                    $id, $name, $desc, $rows, $cols, $buttons, $folders,
                    $sort, $ver, $updated, $hash)
                ON CONFLICT(profile_id) DO UPDATE SET
                    name = excluded.name,
                    description = excluded.description,
                    rows = excluded.rows,
                    columns = excluded.columns,
                    root_buttons_json = excluded.root_buttons_json,
                    folders_json = excluded.folders_json,
                    sort_order = excluded.sort_order,
                    version = excluded.version,
                    updated_utc_ticks = excluded.updated_utc_ticks,
                    content_hash = excluded.content_hash;
                """;

            var buttonDtos = profile.RootButtons.Select(ProfileMapper.ToDto).ToArray();
            var folderDtos = profile.Folders.Select(ProfileMapper.ToDto).ToArray();

            cmd.Parameters.AddWithValue("$id", profile.ProfileId);
            cmd.Parameters.AddWithValue("$name", profile.Name);
            cmd.Parameters.AddWithValue("$desc", (object?)profile.Description ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$rows", profile.Grid.Rows);
            cmd.Parameters.AddWithValue("$cols", profile.Grid.Columns);
            cmd.Parameters.AddWithValue("$buttons", JsonSerializer.Serialize(buttonDtos, InfrastructureJsonContext.Default.ButtonDtoArray));
            cmd.Parameters.AddWithValue("$folders", JsonSerializer.Serialize(folderDtos, InfrastructureJsonContext.Default.FolderDtoArray));
            cmd.Parameters.AddWithValue("$sort", profile.SortOrder);
            cmd.Parameters.AddWithValue("$ver", profile.Version);
            cmd.Parameters.AddWithValue("$updated", profile.UpdatedUtc.UtcTicks);
            cmd.Parameters.AddWithValue("$hash", profile.ContentHash);
            cmd.ExecuteNonQuery();
        }

        BumpBundleMetadata(conn, tx);
        tx.Commit();
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string profileId, CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var tx = conn.BeginTransaction();

        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "DELETE FROM profiles WHERE profile_id = $id;";
            cmd.Parameters.AddWithValue("$id", profileId);
            cmd.ExecuteNonQuery();
        }

        BumpBundleMetadata(conn, tx);
        tx.Commit();
        return Task.CompletedTask;
    }

    public Task<(long Version, string ETag)> GetBundleVersionAsync(CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT config_version, etag FROM bundle_metadata WHERE id = 1;";

        using var reader = cmd.ExecuteReader();
        if (reader.Read())
        {
            return Task.FromResult((reader.GetInt64(0), reader.GetString(1)));
        }

        return Task.FromResult((0L, string.Empty));
    }

    private static void BumpBundleMetadata(SqliteConnection conn, SqliteTransaction tx)
    {
        using var hashCmd = conn.CreateCommand();
        hashCmd.Transaction = tx;
        hashCmd.CommandText = "SELECT profile_id, version, content_hash FROM profiles ORDER BY sort_order, profile_id;";

        var sb = new StringBuilder();
        using (var reader = hashCmd.ExecuteReader())
        {
            while (reader.Read())
            {
                sb.Append(reader.GetString(0)).Append(':').Append(reader.GetInt64(1)).Append(':').Append(reader.GetString(2)).Append(';');
            }
        }

        var etag = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).ToLowerInvariant();

        using var bumpCmd = conn.CreateCommand();
        bumpCmd.Transaction = tx;
        bumpCmd.CommandText = """
            UPDATE bundle_metadata
            SET config_version = config_version + 1,
                etag = $etag
            WHERE id = 1;
            """;
        bumpCmd.Parameters.AddWithValue("$etag", etag);
        bumpCmd.ExecuteNonQuery();
    }

    private static DeckProfile ReadProfile(SqliteDataReader reader)
    {
        var buttonDtos = JsonSerializer.Deserialize(reader.GetString(5), InfrastructureJsonContext.Default.ButtonDtoArray) ?? [];
        var folderDtos = JsonSerializer.Deserialize(reader.GetString(6), InfrastructureJsonContext.Default.FolderDtoArray) ?? [];

        return new DeckProfile(
            reader.GetString(0),
            reader.GetString(1),
            reader.IsDBNull(2) ? null : reader.GetString(2),
            new GridLayout(reader.GetInt32(3), reader.GetInt32(4)),
            buttonDtos.Select(ProfileMapper.ToEntity).ToArray(),
            folderDtos.Select(ProfileMapper.ToEntity).ToArray(),
            reader.GetInt32(7),
            reader.GetInt64(8),
            new DateTimeOffset(reader.GetInt64(9), TimeSpan.Zero),
            reader.GetString(10));
    }
}
