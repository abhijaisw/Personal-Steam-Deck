using PersonalDeck.Application.Pairing;
using PersonalDeck.Application.Transport;
using PersonalDeck.Contracts.Pairing;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.ValueObjects;

namespace PersonalDeck.Application.Tests;

public sealed class PairingAndTransportTests
{
    [Fact]
    public async Task PairingOrchestrator_EnforcesSingleUseAndExpiry()
    {
        var clock = new FakeClock();
        var store = new InMemoryDeviceStore();
        var orchestrator = new PairingOrchestrator(store, new FakeTokenIssuer(), clock);

        var qr = orchestrator.CreatePairingSession(
            "office-laptop",
            "Office Laptop",
            "fp123",
            [new TransportEndpoint(TransportKind.LanWifi, "192.168.1.10", 5190, 1)]);

        Assert.Equal(6, qr.SasCode.Length);

        var req = new PairingHandshakeRequest("phone-1", "Pixel 9", "pk-base64", qr.PairingNonce);
        var first = await orchestrator.CompletePairingAsync(req, "office-laptop", "Office Laptop");
        Assert.True(first.Success);
        Assert.NotNull(first.DeviceToken);

        // Replay of same nonce must fail
        var replay = await orchestrator.CompletePairingAsync(req, "office-laptop", "Office Laptop");
        Assert.False(replay.Success);

        // Expired session must fail
        var qr2 = orchestrator.CreatePairingSession(
            "office-laptop",
            "Office Laptop",
            "fp123",
            [new TransportEndpoint(TransportKind.LanWifi, "192.168.1.10", 5190, 1)],
            TimeSpan.FromSeconds(30));

        clock.UtcNow = clock.UtcNow.AddSeconds(31);
        var expired = await orchestrator.CompletePairingAsync(
            new PairingHandshakeRequest("phone-2", "Pixel 9", "pk", qr2.PairingNonce),
            "office-laptop",
            "Office Laptop");
        Assert.False(expired.Success);
        Assert.Contains("expired", expired.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TransportSelector_OrdersAllSupportedTransportsRespectingPreference()
    {
        var selector = new DefaultTransportSelector();
        var endpoints = new[]
        {
            new TransportEndpoint(TransportKind.PrivateVpn, "100.64.0.2", 5190, 1),
            new TransportEndpoint(TransportKind.Bluetooth, "laptop", 5190, 1, BluetoothAddress: "AA:BB:CC:DD:EE:FF"),
            new TransportEndpoint(TransportKind.HybridWifiBluetooth, "192.168.1.20", 5190, 1, BluetoothAddress: "AA:BB:CC:DD:EE:FF"),
            new TransportEndpoint(TransportKind.LanWifi, "192.168.1.20", 5190, 1),
            new TransportEndpoint(TransportKind.Usb, "127.0.0.1", 5190, 1),
            new TransportEndpoint(TransportKind.LanWifi, "10.0.0.99", 5190, 2, IsEnabled: false)
        };

        var defaultOrder = selector.OrderEndpoints(endpoints);
        Assert.Equal(5, defaultOrder.Count);
        Assert.Equal(
            [TransportKind.Usb, TransportKind.LanWifi, TransportKind.HybridWifiBluetooth, TransportKind.Bluetooth, TransportKind.PrivateVpn],
            defaultOrder.Select(e => e.Kind).ToArray());

        var preferHybrid = selector.OrderEndpoints(endpoints, TransportKind.HybridWifiBluetooth);
        Assert.Equal(TransportKind.HybridWifiBluetooth, preferHybrid[0].Kind);
    }
}
