using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.ValueObjects;
using PersonalDeck.Infrastructure.Persistence;
using PersonalDeck.Infrastructure.Security;

namespace PersonalDeck.Infrastructure.Tests;

public sealed class SqlitePersistenceTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"personaldeck_test_{Guid.NewGuid():N}.db");
    private readonly SqliteConnectionFactory _factory;

    public SqlitePersistenceTests()
    {
        _factory = new SqliteConnectionFactory($"Data Source={_dbPath};Pooling=False");
        SqliteSchemaInitializer.EnsureInitialized(_factory);
    }

    [Fact]
    public async Task DeviceStore_PersistsRevokesAndFiltersRevokedTokens()
    {
        var store = new SqliteDeviceStore(_factory);
        var issuer = new CryptoTokenIssuer();
        var (token, hash) = issuer.IssueDeviceToken("pixel-9", "office-laptop");

        var device = new PairedDevice(
            "pixel-9",
            "Pixel 9 Pro",
            "pk-base64",
            hash,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow,
            IsRevoked: false);

        await store.UpsertPairedDeviceAsync(device);
        var found = await store.FindByTokenHashAsync(issuer.ComputeTokenHash(token));
        Assert.NotNull(found);
        Assert.Equal("Pixel 9 Pro", found.DeviceName);

        await store.RevokeDeviceAsync("pixel-9");
        var afterRevoke = await store.FindByTokenHashAsync(hash);
        Assert.Null(afterRevoke);
    }

    [Fact]
    public async Task DeviceStore_PersistsMultiTransportLaptopHosts()
    {
        var store = new SqliteDeviceStore(_factory);
        var host = new LaptopHost(
            "office-01",
            "Office Laptop",
            5190,
            "abc123fp",
            [
                new TransportEndpoint(TransportKind.Usb, "127.0.0.1", 5190, 0),
                new TransportEndpoint(TransportKind.LanWifi, "192.168.1.40", 5190, 1),
                new TransportEndpoint(TransportKind.PrivateVpn, "100.64.0.10", 5190, 2)
            ],
            TransportKind.LanWifi,
            ConfigVersion: 3,
            ConfigETag: "etag-v3");

        await store.UpsertHostAsync(host);
        var loaded = await store.GetHostAsync("office-01");

        Assert.NotNull(loaded);
        Assert.Equal(3, loaded.Endpoints.Count);
        Assert.Equal(3, loaded.ConfigVersion);
        Assert.Equal("etag-v3", loaded.ConfigETag);
    }

    public void Dispose()
    {
        try
        {
            if (File.Exists(_dbPath))
                File.Delete(_dbPath);
        }
        catch
        {
            // Ignore temp cleanup locks
        }
    }
}
