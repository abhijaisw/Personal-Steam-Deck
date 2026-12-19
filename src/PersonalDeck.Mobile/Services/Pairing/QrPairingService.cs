using System.Net.Http.Json;
using System.Text.Json;
using PersonalDeck.Contracts.Pairing;
using PersonalDeck.Contracts.Serialization;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.Interfaces;
using PersonalDeck.Core.ValueObjects;
using PersonalDeck.Mobile.Services.Security;

namespace PersonalDeck.Mobile.Services.Pairing;

public sealed record QrPairingOutcome(
    bool Success,
    LaptopHost? Host = null,
    string? ErrorMessage = null);

public sealed class QrPairingService
{
    private readonly ISecureTokenVault _tokenVault;
    private readonly IDeviceStore _deviceStore;
    private readonly ITransportSelector _transportSelector;
    private readonly IClock _clock;
    private readonly Func<string, HttpMessageHandler>? _handlerOverride;

    public QrPairingService(
        ISecureTokenVault tokenVault,
        IDeviceStore deviceStore,
        ITransportSelector transportSelector,
        IClock clock,
        Func<string, HttpMessageHandler>? handlerOverride = null)
    {
        _tokenVault = tokenVault;
        _deviceStore = deviceStore;
        _transportSelector = transportSelector;
        _clock = clock;
        _handlerOverride = handlerOverride;
    }

    public bool TryParseQrPayload(string qrJson, out PairingQrPayload? payload, out string? error)
    {
        payload = null;
        error = null;

        if (string.IsNullOrWhiteSpace(qrJson))
        {
            error = "QR payload is empty.";
            return false;
        }

        try
        {
            payload = JsonSerializer.Deserialize(qrJson, ContractsJsonContext.Default.PairingQrPayload);
            if (payload is null ||
                string.IsNullOrWhiteSpace(payload.HostId) ||
                string.IsNullOrWhiteSpace(payload.CertFingerprintSha256) ||
                string.IsNullOrWhiteSpace(payload.PairingNonce) ||
                payload.Endpoints.Count == 0)
            {
                error = "QR payload is missing required host or security fields.";
                payload = null;
                return false;
            }

            if (_clock.UtcTicks > payload.ExpiresUtcTicks)
            {
                error = "Pairing QR code has expired. Generate a new QR code on your laptop.";
                payload = null;
                return false;
            }

            return true;
        }
        catch (JsonException)
        {
            error = "Invalid PersonalDeck QR code format.";
            return false;
        }
    }

    public async Task<QrPairingOutcome> PairAsync(
        PairingQrPayload payload,
        string deviceName,
        CancellationToken ct = default)
    {
        if (_clock.UtcTicks > payload.ExpiresUtcTicks)
            return new QrPairingOutcome(false, ErrorMessage: "Pairing QR code has expired.");

        var (deviceId, publicKey) = await _tokenVault.GetOrCreateDeviceIdentityAsync(ct).ConfigureAwait(false);

        var endpoints = payload.Endpoints
            .Select(e => new TransportEndpoint((TransportKind)e.TransportKind, e.Address, e.Port, e.Priority, e.BluetoothAddress))
            .ToArray();

        var ordered = _transportSelector.OrderEndpoints(endpoints);
        var handshakeReq = new PairingHandshakeRequest(deviceId, deviceName, publicKey, payload.PairingNonce);

        using var handler = _handlerOverride is not null
            ? _handlerOverride(payload.CertFingerprintSha256)
            : PinnedTlsHandlerFactory.CreatePinnedHandler(payload.CertFingerprintSha256);
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5) };

        Exception? lastEx = null;
        foreach (var ep in ordered)
        {
            if (ep.Kind is TransportKind.Bluetooth or TransportKind.HybridWifiBluetooth)
                continue;

            try
            {
                var url = $"https://{ep.Address}:{ep.Port}/api/pairing/complete";
                var resp = await http.PostAsJsonAsync(url, handshakeReq, ContractsJsonContext.Default.PairingHandshakeRequest, ct).ConfigureAwait(false);
                var handshake = await resp.Content.ReadFromJsonAsync(ContractsJsonContext.Default.PairingHandshakeResponse, ct).ConfigureAwait(false);

                if (handshake is { Success: true, DeviceToken: not null })
                {
                    await _tokenVault.SaveTokenAsync(payload.HostId, handshake.DeviceToken, ct).ConfigureAwait(false);

                    var host = new LaptopHost(
                        payload.HostId,
                        payload.HostName,
                        ep.Port,
                        payload.CertFingerprintSha256,
                        endpoints,
                        ep.Kind,
                        LastConnectedUtc: _clock.UtcNow);

                    await _deviceStore.UpsertHostAsync(host, ct).ConfigureAwait(false);
                    return new QrPairingOutcome(true, Host: host);
                }

                return new QrPairingOutcome(false, ErrorMessage: handshake?.ErrorMessage ?? "Host rejected pairing.");
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) // HttpClient's own timeout is a TaskCanceledException too
            {
                lastEx = ex;
            }
        }

        return new QrPairingOutcome(false, ErrorMessage: $"Could not reach '{payload.HostName}': {lastEx?.Message ?? "No reachable endpoints"}");
    }
}
