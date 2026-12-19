using MessagePack;

namespace PersonalDeck.Contracts.Pairing;

[MessagePackObject]
public sealed record PairingEndpointDto(
    [property: Key(0)] int TransportKind,
    [property: Key(1)] string Address,
    [property: Key(2)] int Port,
    [property: Key(3)] int Priority,
    [property: Key(4)] string? BluetoothAddress = null);

[MessagePackObject]
public sealed record PairingQrPayload(
    [property: Key(0)] int ProtocolVersion,
    [property: Key(1)] string HostId,
    [property: Key(2)] string HostName,
    [property: Key(3)] IReadOnlyList<PairingEndpointDto> Endpoints,
    [property: Key(4)] string CertFingerprintSha256,
    [property: Key(5)] string PairingNonce,
    [property: Key(6)] string SasCode,
    [property: Key(7)] long ExpiresUtcTicks);

[MessagePackObject]
public sealed record PairingHandshakeRequest(
    [property: Key(0)] string DeviceId,
    [property: Key(1)] string DeviceName,
    [property: Key(2)] string DevicePublicKeyBase64,
    [property: Key(3)] string PairingNonce);

[MessagePackObject]
public sealed record PairingHandshakeResponse(
    [property: Key(0)] bool Success,
    [property: Key(1)] string? DeviceToken,
    [property: Key(2)] string? HostId,
    [property: Key(3)] string? HostName,
    [property: Key(4)] string? ErrorMessage);
