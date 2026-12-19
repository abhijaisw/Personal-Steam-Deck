using MessagePack;

namespace PersonalDeck.Contracts.Messages;

[MessagePackObject]
public sealed record ExecuteButtonRequest(
    [property: Key(0)] Guid CommandId,
    [property: Key(1)] string ButtonId,
    [property: Key(2)] string ActionId,
    [property: Key(3)] long ClientSentUtcTicks);

[MessagePackObject]
public sealed record ExecuteButtonAck(
    [property: Key(0)] Guid CommandId,
    [property: Key(1)] bool Accepted,
    [property: Key(2)] int StatusCode,
    [property: Key(3)] string? RejectReason,
    [property: Key(4)] long ServerReceivedUtcTicks);

[MessagePackObject]
public sealed record ActionResultEvent(
    [property: Key(0)] Guid CommandId,
    [property: Key(1)] int StatusCode,
    [property: Key(2)] double ExecutionDurationMs,
    [property: Key(3)] long ServerCompletedUtcTicks,
    [property: Key(4)] string? Message = null);

[MessagePackObject]
public sealed record HostStatusSnapshot(
    [property: Key(0)] string HostId,
    [property: Key(1)] string HostName,
    [property: Key(2)] string? ActiveWindowTitle,
    [property: Key(3)] string? ActiveProcessName,
    [property: Key(4)] bool IsMuted,
    [property: Key(5)] int? BatteryPercent,
    [property: Key(6)] long ConfigVersion,
    [property: Key(7)] string? ConfigETag,
    [property: Key(8)] long ServerUtcTicks);

[MessagePackObject]
public sealed record LatencySampleDto(
    [property: Key(0)] Guid CommandId,
    [property: Key(1)] double AckLatencyMs,
    [property: Key(2)] double CompletionLatencyMs,
    [property: Key(3)] double ExecutionDurationMs);
