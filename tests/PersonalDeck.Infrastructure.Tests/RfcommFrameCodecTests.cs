using MessagePack;
using PersonalDeck.Contracts.Messages;
using PersonalDeck.Contracts.Transport;
using PersonalDeck.Infrastructure.Transport;

namespace PersonalDeck.Infrastructure.Tests;

public sealed class RfcommFrameCodecTests
{
    [Fact]
    public async Task RfcommFrameCodec_RoundTripsAuthAndExecuteFrames()
    {
        await using var ms = new MemoryStream();
        var auth = new RfcommAuthRequest("pd_test_token");
        var cmd = new ExecuteButtonRequest(Guid.NewGuid(), "b1", "teams.mute", DateTimeOffset.UtcNow.UtcTicks);

        await RfcommFrameCodec.WriteFrameAsync(ms, RfcommFrameType.AuthRequest, auth);
        await RfcommFrameCodec.WriteFrameAsync(ms, RfcommFrameType.ExecuteRequest, cmd);

        ms.Position = 0;

        var f1 = await RfcommFrameCodec.ReadFrameAsync(ms);
        Assert.NotNull(f1);
        Assert.Equal(RfcommFrameType.AuthRequest, f1.Value.FrameType);
        var restoredAuth = MessagePackSerializer.Deserialize<RfcommAuthRequest>(f1.Value.Payload);
        Assert.Equal(auth, restoredAuth);

        var f2 = await RfcommFrameCodec.ReadFrameAsync(ms);
        Assert.NotNull(f2);
        Assert.Equal(RfcommFrameType.ExecuteRequest, f2.Value.FrameType);
        var restoredCmd = MessagePackSerializer.Deserialize<ExecuteButtonRequest>(f2.Value.Payload);
        Assert.Equal(cmd, restoredCmd);
    }

    [Fact]
    public async Task RfcommFrameCodec_RejectsOversizedFrames()
    {
        await using var ms = new MemoryStream();
        var oversizedLen = BitConverter.GetBytes(RfcommFrameCodec.MaxFrameBytes + 100);
        await ms.WriteAsync(oversizedLen);
        ms.Position = 0;

        await Assert.ThrowsAsync<InvalidDataException>(() => RfcommFrameCodec.ReadFrameAsync(ms));
    }
}
