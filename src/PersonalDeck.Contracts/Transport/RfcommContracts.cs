using MessagePack;

namespace PersonalDeck.Contracts.Transport;

public enum RfcommFrameType : byte
{
    AuthRequest = 1,
    AuthResponse = 2,
    ExecuteRequest = 3,
    ExecuteAck = 4,
    ActionResult = 5,
    Ping = 6,
    Pong = 7
}

[MessagePackObject]
public sealed record RfcommAuthRequest([property: Key(0)] string DeviceToken);

[MessagePackObject]
public sealed record RfcommAuthResponse(
    [property: Key(0)] bool Authenticated,
    [property: Key(1)] string? DeviceId,
    [property: Key(2)] string? Error);
