using System.Buffers.Binary;
using MessagePack;
using PersonalDeck.Contracts.Transport;

namespace PersonalDeck.Infrastructure.Transport;

/// <summary>
/// Length-prefixed binary framing for MessagePack payloads over Bluetooth RFCOMM streams.
/// Frame layout: [4-byte little-endian payload length][1-byte RfcommFrameType][MessagePack bytes].
/// </summary>
public static class RfcommFrameCodec
{
    public const int MaxFrameBytes = 64 * 1024;
    public const string ServiceUuidString = "d4e5f6a7-8b9c-4d1e-9f2a-112233445566";

    public static async Task WriteFrameAsync<T>(
        Stream stream,
        RfcommFrameType frameType,
        T payload,
        CancellationToken ct = default)
    {
        var body = MessagePackSerializer.Serialize(payload, cancellationToken: ct);
        if (body.Length + 1 > MaxFrameBytes)
            throw new InvalidOperationException($"RFCOMM frame exceeds {MaxFrameBytes} byte limit.");

        var packet = new byte[4 + 1 + body.Length];
        BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(0, 4), body.Length + 1);
        packet[4] = (byte)frameType;
        Buffer.BlockCopy(body, 0, packet, 5, body.Length);

        await stream.WriteAsync(packet, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    public static async Task<(RfcommFrameType FrameType, byte[] Payload)?> ReadFrameAsync(
        Stream stream,
        CancellationToken ct = default)
    {
        var lenBuf = new byte[4];
        if (!await ReadExactAsync(stream, lenBuf, ct).ConfigureAwait(false))
            return null;

        var frameLen = BinaryPrimitives.ReadInt32LittleEndian(lenBuf);
        if (frameLen is <= 0 or > MaxFrameBytes)
            throw new InvalidDataException($"Invalid RFCOMM frame length: {frameLen}.");

        var frameBuf = new byte[frameLen];
        if (!await ReadExactAsync(stream, frameBuf, ct).ConfigureAwait(false))
            return null;

        var frameType = (RfcommFrameType)frameBuf[0];
        var payload = new byte[frameLen - 1];
        Buffer.BlockCopy(frameBuf, 1, payload, 0, payload.Length);
        return (frameType, payload);
    }

    private static async Task<bool> ReadExactAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(offset, buffer.Length - offset), ct).ConfigureAwait(false);
            if (read == 0)
                return false;
            offset += read;
        }
        return true;
    }
}
