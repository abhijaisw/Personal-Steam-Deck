using System.Text.Json;
using Microsoft.Data.Sqlite;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.Interfaces;
using PersonalDeck.Core.ValueObjects;

namespace PersonalDeck.Infrastructure.Persistence;

public sealed class SqliteDeviceStore : IDeviceStore
{
    private readonly SqliteConnectionFactory _factory;

    public SqliteDeviceStore(SqliteConnectionFactory factory)
    {
        _factory = factory;
    }

    public Task<IReadOnlyList<PairedDevice>> GetPairedDevicesAsync(CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT device_id, device_name, public_key_base64, token_hash_sha256,
                   paired_utc_ticks, last_seen_utc_ticks, is_revoked
            FROM paired_devices
            ORDER BY paired_utc_ticks DESC;
            """;

        var list = new List<PairedDevice>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(ReadDevice(reader));
        }

        return Task.FromResult<IReadOnlyList<PairedDevice>>(list);
    }

    public Task<PairedDevice?> GetPairedDeviceAsync(string deviceId, CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT device_id, device_name, public_key_base64, token_hash_sha256,
                   paired_utc_ticks, last_seen_utc_ticks, is_revoked
            FROM paired_devices
            WHERE device_id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", deviceId);

        using var reader = cmd.ExecuteReader();
        return Task.FromResult(reader.Read() ? ReadDevice(reader) : null);
    }

    public Task<PairedDevice?> FindByTokenHashAsync(string tokenHashSha256, CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT device_id, device_name, public_key_base64, token_hash_sha256,
                   paired_utc_ticks, last_seen_utc_ticks, is_revoked
            FROM paired_devices
            WHERE token_hash_sha256 = $hash AND is_revoked = 0;
            """;
        cmd.Parameters.AddWithValue("$hash", tokenHashSha256);

        using var reader = cmd.ExecuteReader();
        return Task.FromResult(reader.Read() ? ReadDevice(reader) : null);
    }

    public Task UpsertPairedDeviceAsync(PairedDevice device, CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO paired_devices (
                device_id, device_name, public_key_base64, token_hash_sha256,
                paired_utc_ticks, last_seen_utc_ticks, is_revoked)
            VALUES ($id, $name, $pk, $hash, $paired, $seen, $revoked)
            ON CONFLICT(device_id) DO UPDATE SET
                device_name = excluded.device_name,
                public_key_base64 = excluded.public_key_base64,
                token_hash_sha256 = excluded.token_hash_sha256,
                last_seen_utc_ticks = excluded.last_seen_utc_ticks,
                is_revoked = excluded.is_revoked;
            """;

        cmd.Parameters.AddWithValue("$id", device.DeviceId);
        cmd.Parameters.AddWithValue("$name", device.DeviceName);
        cmd.Parameters.AddWithValue("$pk", device.PublicKeyBase64);
        cmd.Parameters.AddWithValue("$hash", device.TokenHashSha256);
        cmd.Parameters.AddWithValue("$paired", device.PairedUtc.UtcTicks);
        cmd.Parameters.AddWithValue("$seen", device.LastSeenUtc.HasValue ? device.LastSeenUtc.Value.UtcTicks : DBNull.Value);
        cmd.Parameters.AddWithValue("$revoked", device.IsRevoked ? 1 : 0);
        cmd.ExecuteNonQuery();

        return Task.CompletedTask;
    }

    public Task RevokeDeviceAsync(string deviceId, CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE paired_devices SET is_revoked = 1 WHERE device_id = $id;";
        cmd.Parameters.AddWithValue("$id", deviceId);
        cmd.ExecuteNonQuery();
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<LaptopHost>> GetHostsAsync(CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT host_id, host_name, port, cert_fingerprint_sha256, endpoints_json,
                   preferred_transport, config_version, config_etag, last_connected_utc_ticks
            FROM laptop_hosts
            ORDER BY host_name ASC;
            """;

        var list = new List<LaptopHost>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(ReadHost(reader));
        }

        return Task.FromResult<IReadOnlyList<LaptopHost>>(list);
    }

    public Task<LaptopHost?> GetHostAsync(string hostId, CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT host_id, host_name, port, cert_fingerprint_sha256, endpoints_json,
                   preferred_transport, config_version, config_etag, last_connected_utc_ticks
            FROM laptop_hosts
            WHERE host_id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", hostId);

        using var reader = cmd.ExecuteReader();
        return Task.FromResult(reader.Read() ? ReadHost(reader) : null);
    }

    public Task UpsertHostAsync(LaptopHost host, CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO laptop_hosts (
                host_id, host_name, port, cert_fingerprint_sha256, endpoints_json,
                preferred_transport, config_version, config_etag, last_connected_utc_ticks)
            VALUES ($id, $name, $port, $fp, $endpoints, $pref, $ver, $etag, $last)
            ON CONFLICT(host_id) DO UPDATE SET
                host_name = excluded.host_name,
                port = excluded.port,
                cert_fingerprint_sha256 = excluded.cert_fingerprint_sha256,
                endpoints_json = excluded.endpoints_json,
                preferred_transport = excluded.preferred_transport,
                config_version = excluded.config_version,
                config_etag = excluded.config_etag,
                last_connected_utc_ticks = excluded.last_connected_utc_ticks;
            """;

        cmd.Parameters.AddWithValue("$id", host.HostId);
        cmd.Parameters.AddWithValue("$name", host.HostName);
        cmd.Parameters.AddWithValue("$port", host.Port);
        cmd.Parameters.AddWithValue("$fp", host.CertFingerprintSha256);
        cmd.Parameters.AddWithValue("$endpoints", JsonSerializer.Serialize(host.Endpoints.ToArray(), InfrastructureJsonContext.Default.TransportEndpointArray));
        cmd.Parameters.AddWithValue("$pref", (int)host.PreferredTransport);
        cmd.Parameters.AddWithValue("$ver", host.ConfigVersion);
        cmd.Parameters.AddWithValue("$etag", (object?)host.ConfigETag ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$last", host.LastConnectedUtc.HasValue ? host.LastConnectedUtc.Value.UtcTicks : DBNull.Value);
        cmd.ExecuteNonQuery();

        return Task.CompletedTask;
    }

    public Task RemoveHostAsync(string hostId, CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM laptop_hosts WHERE host_id = $id;";
        cmd.Parameters.AddWithValue("$id", hostId);
        cmd.ExecuteNonQuery();
        return Task.CompletedTask;
    }

    private static PairedDevice ReadDevice(SqliteDataReader reader) => new(
        reader.GetString(0),
        reader.GetString(1),
        reader.GetString(2),
        reader.GetString(3),
        new DateTimeOffset(reader.GetInt64(4), TimeSpan.Zero),
        reader.IsDBNull(5) ? null : new DateTimeOffset(reader.GetInt64(5), TimeSpan.Zero),
        reader.GetInt32(6) == 1);

    private static LaptopHost ReadHost(SqliteDataReader reader)
    {
        var endpoints = JsonSerializer.Deserialize(reader.GetString(4), InfrastructureJsonContext.Default.TransportEndpointArray) ?? [];
        return new LaptopHost(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetInt32(2),
            reader.GetString(3),
            endpoints,
            (TransportKind)reader.GetInt32(5),
            reader.GetInt64(6),
            reader.IsDBNull(7) ? null : reader.GetString(7),
            reader.IsDBNull(8) ? null : new DateTimeOffset(reader.GetInt64(8), TimeSpan.Zero));
    }
}
