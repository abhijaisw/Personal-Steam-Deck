using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using PersonalDeck.Contracts.Hubs;
using PersonalDeck.Contracts.Pairing;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Interfaces;
using PersonalDeck.Core.ValueObjects;

namespace PersonalDeck.Application.Pairing;

public interface ITokenIssuer
{
    (string PlaintextToken, string TokenHashSha256) IssueDeviceToken(string deviceId, string hostId);
    string ComputeTokenHash(string plaintextToken);
}

public sealed class PairingOrchestrator
{
    private readonly ConcurrentDictionary<string, PairingSession> _sessions = new(StringComparer.Ordinal);
    private readonly IDeviceStore _deviceStore;
    private readonly ITokenIssuer _tokenIssuer;
    private readonly IClock _clock;

    public PairingOrchestrator(
        IDeviceStore deviceStore,
        ITokenIssuer tokenIssuer,
        IClock clock)
    {
        _deviceStore = deviceStore;
        _tokenIssuer = tokenIssuer;
        _clock = clock;
    }

    public PairingQrPayload CreatePairingSession(
        string hostId,
        string hostName,
        string certFingerprintSha256,
        IReadOnlyList<TransportEndpoint> endpoints,
        TimeSpan? ttl = null)
    {
        PurgeExpiredSessions();

        var now = _clock.UtcNow;
        var expires = now.Add(ttl ?? TimeSpan.FromSeconds(120));
        var nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var sasCode = RandomNumberGenerator.GetInt32(100000, 1000000).ToString(CultureInfo.InvariantCulture);
        var sessionId = Guid.NewGuid().ToString("N");

        var session = new PairingSession(sessionId, nonce, sasCode, now, expires, IsUsed: false);
        _sessions[nonce] = session;

        var dtoEndpoints = endpoints
            .Where(e => e.IsEnabled)
            .Select(e => new PairingEndpointDto((int)e.Kind, e.Address, e.Port, e.Priority, e.BluetoothAddress))
            .ToArray();

        return new PairingQrPayload(
            DeckProtocolConstants.ProtocolVersion,
            hostId,
            hostName,
            dtoEndpoints,
            certFingerprintSha256,
            nonce,
            sasCode,
            expires.UtcTicks);
    }

    public async Task<PairingHandshakeResponse> CompletePairingAsync(
        PairingHandshakeRequest request,
        string hostId,
        string hostName,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.DeviceId) ||
            string.IsNullOrWhiteSpace(request.DeviceName) ||
            string.IsNullOrWhiteSpace(request.DevicePublicKeyBase64) ||
            string.IsNullOrWhiteSpace(request.PairingNonce))
        {
            return new PairingHandshakeResponse(false, null, null, null, "Invalid pairing request fields.");
        }

        if (!_sessions.TryRemove(request.PairingNonce, out var session))
        {
            return new PairingHandshakeResponse(false, null, null, null, "Pairing session not found or already used.");
        }

        if (session.IsUsed || _clock.UtcNow > session.ExpiresUtc)
        {
            return new PairingHandshakeResponse(false, null, null, null, "Pairing session expired.");
        }

        var (plaintextToken, tokenHash) = _tokenIssuer.IssueDeviceToken(request.DeviceId, hostId);
        var device = new PairedDevice(
            request.DeviceId,
            request.DeviceName,
            request.DevicePublicKeyBase64,
            tokenHash,
            _clock.UtcNow,
            _clock.UtcNow,
            IsRevoked: false);

        await _deviceStore.UpsertPairedDeviceAsync(device, ct).ConfigureAwait(false);

        return new PairingHandshakeResponse(true, plaintextToken, hostId, hostName, null);
    }

    private void PurgeExpiredSessions()
    {
        var now = _clock.UtcNow;
        foreach (var kvp in _sessions)
        {
            if (kvp.Value.ExpiresUtc < now)
                _sessions.TryRemove(kvp.Key, out _);
        }
    }
}
