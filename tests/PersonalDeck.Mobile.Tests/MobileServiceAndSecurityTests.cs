using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using PersonalDeck.Application.Pairing;
using PersonalDeck.Application.Profiles;
using PersonalDeck.Application.Time;
using PersonalDeck.Application.Transport;
using PersonalDeck.Contracts.Messages;
using PersonalDeck.Contracts.Pairing;
using PersonalDeck.Contracts.Profiles;
using PersonalDeck.Contracts.Serialization;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.ValueObjects;
using PersonalDeck.Desktop.Security;
using PersonalDeck.Infrastructure.Persistence;
using PersonalDeck.Infrastructure.Security;
using PersonalDeck.Mobile.Services.Connectivity;
using PersonalDeck.Mobile.Services.Data;
using PersonalDeck.Mobile.Services.Pairing;
using PersonalDeck.Mobile.Services.Security;

namespace PersonalDeck.Mobile.Tests;

internal sealed class InMemoryTokenVault : ISecureTokenVault
{
    private readonly Dictionary<string, string> _tokens = new(StringComparer.Ordinal);
    public string DeviceId { get; } = $"and-test-{Guid.NewGuid():N}";
    public string PublicKey { get; } = "test-ecdsa-pk";

    public Task SaveTokenAsync(string hostId, string token, CancellationToken ct = default)
    {
        _tokens[hostId] = token;
        return Task.CompletedTask;
    }

    public Task<string?> GetTokenAsync(string hostId, CancellationToken ct = default)
        => Task.FromResult(_tokens.TryGetValue(hostId, out var tok) ? tok : null);

    public Task DeleteTokenAsync(string hostId, CancellationToken ct = default)
    {
        _tokens.Remove(hostId);
        return Task.CompletedTask;
    }

    public Task<(string DeviceId, string PublicKeyBase64)> GetOrCreateDeviceIdentityAsync(CancellationToken ct = default)
        => Task.FromResult((DeviceId, PublicKey));
}

public sealed class MobileServiceAndSecurityTests
{
    [Fact]
    public void QrPairingService_RejectsExpiredOrMalformedQrPayloads()
    {
        var clock = new SystemClock();
        var dbPath = Path.Combine(Path.GetTempPath(), $"pd_mob_qr_{Guid.NewGuid():N}.db");
        try
        {
            var factory = new SqliteConnectionFactory($"Data Source={dbPath};Pooling=False");
            SqliteSchemaInitializer.EnsureInitialized(factory);
            var service = new QrPairingService(
                new InMemoryTokenVault(),
                new SqliteDeviceStore(factory),
                new DefaultTransportSelector(),
                clock);

            Assert.False(service.TryParseQrPayload("not-json", out _, out _));

            var expired = new PairingQrPayload(
                1, "h1", "Laptop",
                [new PairingEndpointDto((int)TransportKind.LanWifi, "192.168.1.5", 5190, 1)],
                "fp", "nonce", "123456",
                clock.UtcNow.AddSeconds(-10).UtcTicks);

            var expiredJson = JsonSerializer.Serialize(expired, ContractsJsonContext.Default.PairingQrPayload);
            var ok = service.TryParseQrPayload(expiredJson, out _, out var error);

            Assert.False(ok);
            Assert.Contains("expired", error, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (File.Exists(dbPath))
                File.Delete(dbPath);
        }
    }

    [Fact]
    public void PinnedTlsHandler_ValidatesFingerprintCallback()
    {
        using var cert = TlsCertificateManager.CreateSelfSignedServerCertificate("laptop", [IPAddress.Loopback]);
        var validFp = TlsCertificateManager.GetSha256Fingerprint(cert);

        using var goodHandler = (HttpClientHandler)PinnedTlsHandlerFactory.CreatePinnedHandler(validFp);
        using var badHandler = (HttpClientHandler)PinnedTlsHandlerFactory.CreatePinnedHandler(new string('f', 64));

        Assert.NotNull(goodHandler.ServerCertificateCustomValidationCallback);
        Assert.True(goodHandler.ServerCertificateCustomValidationCallback!(new HttpRequestMessage(), cert, null, System.Net.Security.SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.False(badHandler.ServerCertificateCustomValidationCallback!(new HttpRequestMessage(), cert, null, System.Net.Security.SslPolicyErrors.None));
    }

    [Fact]
    public async Task MobileProfileCacheService_CachesOfflineAndSyncsETagUpdates()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"pd_mob_cache_{Guid.NewGuid():N}.db");
        try
        {
            var factory = new SqliteConnectionFactory($"Data Source={dbPath};Pooling=False");
            SqliteSchemaInitializer.EnsureInitialized(factory);
            var clock = new SystemClock();
            var profRepo = new SqliteProfileRepository(factory);
            var actRepo = new SqliteActionRepository(factory);
            var portability = new ConfigPortabilityService(profRepo, actRepo, clock);
            var cache = new MobileProfileCacheService(profRepo, actRepo, portability);

            var bundle = new ConfigBundleDto(
                1, 5, "etag-5", clock.UtcTicks, "office",
                [new ProfileDto("teams", "Microsoft Teams", null, 4, 3,
                    [new ButtonDto("b1", 0, 0, "Mute", new ButtonStyleDto("#1E293B", "#F8FAFC", null, null, 14), "teams.mute", null, null, 1, 1)],
                    [], 0, 1, clock.UtcTicks, "h1")],
                [new ActionDto("teams.mute", "Mute", (int)ActionKind.KeyboardShortcut, "teams.mute", null, null, 120, null)]);

            var applied = await cache.ApplySyncResponseAsync(new SyncProfilesResponse(false, bundle));
            Assert.True(applied);
            Assert.Single(cache.Profiles);
            Assert.NotNull(cache.GetCachedAction("teams.mute"));

            // UpToDate response must not rewrite cache
            var skipped = await cache.ApplySyncResponseAsync(new SyncProfilesResponse(true, null));
            Assert.False(skipped);
        }
        finally
        {
            if (File.Exists(dbPath))
                File.Delete(dbPath);
        }
    }

    [Fact]
    public void MultiHostManager_SwitchesActiveHostInMemoryWithoutReconnect()
    {
        var vault = new InMemoryTokenVault();
        var mgr = new MultiHostSignalRManager(vault, new DefaultTransportSelector(), NullLogger<MultiHostSignalRManager>.Instance);

        var office = new LaptopHost("office", "Office Laptop", 5190, "fp1", [new TransportEndpoint(TransportKind.LanWifi, "192.168.1.10", 5190, 1)]);
        var personal = new LaptopHost("personal", "Personal Laptop", 5190, "fp2", [new TransportEndpoint(TransportKind.LanWifi, "192.168.1.20", 5190, 1)]);

        mgr.RegisterHost(office);
        mgr.RegisterHost(personal);

        Assert.Equal("office", mgr.ActiveHostId);
        Assert.True(mgr.SetActiveHost("personal"));
        Assert.Equal("personal", mgr.ActiveHostId);
        Assert.Equal("Personal Laptop", mgr.ActiveSession?.Host.HostName);
    }

    [Fact]
    public void MultiHostManager_ReselectingTheActiveHostFromItsChangedEvent_DoesNotLoop()
    {
        var mgr = new MultiHostSignalRManager(new InMemoryTokenVault(), new DefaultTransportSelector(), NullLogger<MultiHostSignalRManager>.Instance);
        mgr.RegisterHost(new LaptopHost("office", "Office Laptop", 5190, "fp1", [new TransportEndpoint(TransportKind.LanWifi, "192.168.1.10", 5190, 1)]));

        // Mirrors DeckViewModel: the handler re-selects the host it was told about (capped so a regression fails instead of overflowing).
        var raised = 0;
        mgr.ActiveHostChanged += id => { if (++raised < 5 && id is not null) mgr.SetActiveHost(id); };

        mgr.SetActiveHost("office");

        Assert.Equal(0, raised);
    }

    [Fact]
    public async Task QrPairingService_HostTimesOut_ReturnsFailureInsteadOfThrowing()
    {
        var clock = new SystemClock();
        var dbPath = Path.Combine(Path.GetTempPath(), $"pd_mob_qr_{Guid.NewGuid():N}.db");
        try
        {
            var factory = new SqliteConnectionFactory($"Data Source={dbPath};Pooling=False");
            SqliteSchemaInitializer.EnsureInitialized(factory);
            var service = new QrPairingService(
                new InMemoryTokenVault(), new SqliteDeviceStore(factory), new DefaultTransportSelector(), clock,
                _ => new TimingOutHandler());

            var payload = new PairingQrPayload(
                1, "h1", "Laptop",
                [new PairingEndpointDto((int)TransportKind.LanWifi, "192.168.1.5", 5190, 1)],
                "fp", "nonce", "123456",
                clock.UtcNow.AddMinutes(2).UtcTicks);

            var outcome = await service.PairAsync(payload, "Phone");

            Assert.False(outcome.Success);
            Assert.Contains("Could not reach", outcome.ErrorMessage);
        }
        finally
        {
            if (File.Exists(dbPath))
                File.Delete(dbPath);
        }
    }

    private sealed class TimingOutHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => throw new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout of 5 seconds elapsing.");
    }

    [Fact]
    public async Task Session_BluetoothOnlyHost_ConnectsAndRunsPressesOverBluetooth()
    {
        var bt = new FakeBluetoothTransport();
        var session = await CreateSessionAsync([BtEndpoint], bt);

        Assert.True(await session.ConnectAsync());
        Assert.Equal(ConnectionState.Connected, session.State);
        Assert.Equal(TransportKind.Bluetooth, session.ActiveEndpoint?.Kind);

        var cmdId = Guid.NewGuid();
        var result = await session.ExecuteButtonAsync(cmdId, "btn-1", "teams.mute");

        Assert.Equal((int)ExecutionStatus.Succeeded, result.StatusCode);
        Assert.Equal([cmdId], bt.Executed);
    }

    [Fact]
    public async Task Session_WifiUnreachable_FallsBackToBluetoothForTheSameLaptop()
    {
        var bt = new FakeBluetoothTransport();
        var session = await CreateSessionAsync([UnreachableLanEndpoint(), BtEndpoint], bt);

        Assert.True(await session.ConnectAsync());
        Assert.Equal(TransportKind.Bluetooth, session.ActiveEndpoint?.Kind);

        var result = await session.ExecuteButtonAsync(Guid.NewGuid(), "btn-1", "teams.mute");
        Assert.Equal((int)ExecutionStatus.Succeeded, result.StatusCode);
        Assert.Single(bt.Executed);
    }

    [Fact]
    public async Task Session_NotYetConnected_ReconnectsBluetoothOnPress()
    {
        var bt = new FakeBluetoothTransport();
        var session = await CreateSessionAsync([BtEndpoint], bt);

        var result = await session.ExecuteButtonAsync(Guid.NewGuid(), "btn-1", "teams.mute");

        Assert.Equal((int)ExecutionStatus.Succeeded, result.StatusCode);
        Assert.Equal(1, bt.ConnectCalls);
    }

    [Fact]
    public async Task Session_BluetoothLinkDrops_ReportsFailureThenReconnectsOnNextPress()
    {
        var bt = new FakeBluetoothTransport();
        var session = await CreateSessionAsync([BtEndpoint], bt);
        await session.ConnectAsync();

        bt.FailNextExecute = true;
        var failed = await session.ExecuteButtonAsync(Guid.NewGuid(), "btn-1", "teams.mute");
        Assert.Equal((int)ExecutionStatus.Failed, failed.StatusCode);
        Assert.Equal(ConnectionState.Disconnected, session.State);

        var next = await session.ExecuteButtonAsync(Guid.NewGuid(), "btn-1", "teams.mute");
        Assert.Equal((int)ExecutionStatus.Succeeded, next.StatusCode);
        Assert.Equal(2, bt.ConnectCalls);
    }

    [Fact]
    public async Task Session_HostWithoutBluetoothEndpoint_NeverCreatesBluetoothLink()
    {
        var created = 0;
        var vault = new InMemoryTokenVault();
        var host = new LaptopHost("office", "Office", 5190, "fp", [UnreachableLanEndpoint()]);
        await vault.SaveTokenAsync(host.HostId, "pd_token");
        var session = new HostConnectionSession(host, vault, new DefaultTransportSelector(), NullLogger.Instance,
            bluetoothFactory: () => { created++; return new FakeBluetoothTransport(); });

        Assert.False(await session.ConnectAsync());
        Assert.Equal(0, created);
    }

    private static readonly TransportEndpoint BtEndpoint =
        new(TransportKind.Bluetooth, "5C:66:6C:53:9F:B8", 0, 3, BluetoothAddress: "5C:66:6C:53:9F:B8");

    // A loopback port nobody listens on: the Wi-Fi attempt fails fast instead of waiting for a timeout.
    private static TransportEndpoint UnreachableLanEndpoint()
    {
        using var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return new TransportEndpoint(TransportKind.LanWifi, "127.0.0.1", port, 1);
    }

    private static async Task<HostConnectionSession> CreateSessionAsync(TransportEndpoint[] endpoints, FakeBluetoothTransport bt)
    {
        var vault = new InMemoryTokenVault();
        var host = new LaptopHost("office", "Office", 5190, "fp", endpoints);
        await vault.SaveTokenAsync(host.HostId, "pd_token");
        return new HostConnectionSession(host, vault, new DefaultTransportSelector(), NullLogger.Instance,
            bluetoothFactory: () => bt);
    }
}

internal sealed class FakeBluetoothTransport : IButtonTransport
{
    public int ConnectCalls { get; private set; }
    public bool FailNextExecute { get; set; }
    public List<Guid> Executed { get; } = [];

    public TransportKind Kind => TransportKind.Bluetooth;
    public ConnectionState State { get; private set; } = ConnectionState.Disconnected;
    public TransportEndpoint? ActiveEndpoint { get; private set; }
    public bool SupportsLowLatencyStreaming => true;

    public Task ConnectAsync(TransportEndpoint endpoint, string? certFingerprintSha256, CancellationToken ct = default)
    {
        ConnectCalls++;
        State = ConnectionState.Connected;
        ActiveEndpoint = endpoint;
        return Task.CompletedTask;
    }

    public Task<ActionResultEvent> ExecuteAsync(ExecuteButtonRequest request, CancellationToken ct = default)
    {
        if (FailNextExecute)
        {
            FailNextExecute = false;
            throw new IOException("Bluetooth socket closed.");
        }

        Executed.Add(request.CommandId);
        return Task.FromResult(new ActionResultEvent(request.CommandId, (int)ExecutionStatus.Succeeded, 1, DateTimeOffset.UtcNow.UtcTicks, "BT OK"));
    }

    public Task DisconnectAsync(CancellationToken ct = default)
    {
        State = ConnectionState.Disconnected;
        ActiveEndpoint = null;
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
