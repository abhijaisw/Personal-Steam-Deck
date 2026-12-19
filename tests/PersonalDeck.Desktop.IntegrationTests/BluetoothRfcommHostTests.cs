using System.IO.Pipelines;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MessagePack;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PersonalDeck.Application.Pairing;
using PersonalDeck.Contracts.Messages;
using PersonalDeck.Contracts.Pairing;
using PersonalDeck.Contracts.Transport;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.ValueObjects;
using PersonalDeck.Desktop.Configuration;
using PersonalDeck.Desktop.Connectivity;
using PersonalDeck.Desktop.Security;
using PersonalDeck.Infrastructure.Transport;

namespace PersonalDeck.Desktop.IntegrationTests;

/// <summary>Drives the Bluetooth RFCOMM server over in-memory pipes instead of a real Bluetooth socket.</summary>
public sealed class BluetoothRfcommHostTests : IClassFixture<DesktopHostFactory>
{
    private readonly DesktopHostFactory _factory;

    public BluetoothRfcommHostTests(DesktopHostFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public void FormatAddress_ProducesAndroidStyleMacAddress()
    {
        Assert.Equal("5C:66:6C:53:9F:B8", BluetoothRfcommHostService.FormatAddress(0x5C666C539FB8UL));
        Assert.Equal("00:00:00:00:00:01", BluetoothRfcommHostService.FormatAddress(1UL));
    }

    [Fact]
    public async Task BluetoothClient_RunsActions_AndIsCutOffWhenDeviceIsRevoked()
    {
        var token = await PairTestDeviceAsync("pixel-bt-revoke");
        var link = new Link(ActivatorUtilities.CreateInstance<BluetoothRfcommHostService>(_factory.Services));

        Assert.True(await link.AuthenticateAsync(token));
        var result = await link.PressAsync("btn-bt-1");
        Assert.Equal((int)ExecutionStatus.Succeeded, result.StatusCode);

        using var api = _factory.CreateClient();
        api.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        (await api.PostAsync("/api/devices/pixel-bt-revoke/revoke", content: null)).EnsureSuccessStatusCode();

        // The server must end the Bluetooth session on its own, like it aborts SignalR connections.
        await link.Serving.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task BluetoothClient_SlowAction_TimesOutAndSessionKeepsWorking()
    {
        var token = await PairTestDeviceAsync("pixel-bt-timeout");
        var service = ActivatorUtilities.CreateInstance<BluetoothRfcommHostService>(
            _factory.Services, Options.Create(new DesktopAgentOptions { ExecutionTimeoutMs = 500 }));
        var link = new Link(service);
        Assert.True(await link.AuthenticateAsync(token));

        _factory.TestExecutor.SimulatedDelayMs = 5000;
        try
        {
            var slow = await link.PressAsync("btn-bt-slow").WaitAsync(TimeSpan.FromSeconds(4));
            Assert.Equal((int)ExecutionStatus.Failed, slow.StatusCode);
            Assert.Contains("timed out", slow.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            _factory.TestExecutor.SimulatedDelayMs = 0;
        }

        var next = await link.PressAsync("btn-bt-next");
        Assert.Equal((int)ExecutionStatus.Succeeded, next.StatusCode);
        Assert.False(link.Serving.IsCompleted);
    }

    [Fact]
    public async Task BluetoothClient_WithUnknownToken_IsRejected()
    {
        var link = new Link(ActivatorUtilities.CreateInstance<BluetoothRfcommHostService>(_factory.Services));
        Assert.False(await link.AuthenticateAsync("pd_not-a-real-token"));
    }

    private async Task<string> PairTestDeviceAsync(string deviceId)
    {
        using var scope = _factory.Services.CreateScope();
        var orchestrator = scope.ServiceProvider.GetRequiredService<PairingOrchestrator>();
        var identity = scope.ServiceProvider.GetRequiredService<HostIdentityAndCertProvider>();
        var qr = orchestrator.CreatePairingSession(identity.HostId, "TestLaptop", identity.CertFingerprintSha256,
            [new TransportEndpoint(TransportKind.LanWifi, "127.0.0.1", 5190, 1)]);

        using var client = _factory.CreateClient();
        var resp = await client.PostAsJsonAsync("/api/pairing/complete",
            new PairingHandshakeRequest(deviceId, deviceId, "pk-test", qr.PairingNonce));
        resp.EnsureSuccessStatusCode();
        var handshake = await resp.Content.ReadFromJsonAsync<PairingHandshakeResponse>();
        return handshake!.DeviceToken!;
    }

    /// <summary>A phone-side view of one RFCOMM session: two pipes stand in for the socket's two directions.</summary>
    private sealed class Link
    {
        private readonly Pipe _toServer = new();
        private readonly Pipe _toClient = new();
        private readonly Stream _send;
        private readonly Stream _receive;

        public Task Serving { get; }

        public Link(BluetoothRfcommHostService service)
        {
            _send = _toServer.Writer.AsStream();
            _receive = _toClient.Reader.AsStream();
            // Aborting closes the phone->laptop direction, which is what disposing the real socket does to the server's read.
            Serving = service.ServeClientAsync(_toServer.Reader.AsStream(), _toClient.Writer.AsStream(),
                () => _toServer.Writer.Complete(), CancellationToken.None);
        }

        public async Task<bool> AuthenticateAsync(string token)
        {
            await RfcommFrameCodec.WriteFrameAsync(_send, RfcommFrameType.AuthRequest, new RfcommAuthRequest(token));
            var frame = await ReadAsync(RfcommFrameType.AuthResponse);
            return MessagePackSerializer.Deserialize<RfcommAuthResponse>(frame).Authenticated;
        }

        public async Task<ActionResultEvent> PressAsync(string buttonId)
        {
            var request = new ExecuteButtonRequest(Guid.NewGuid(), buttonId, "teams.mute", DateTimeOffset.UtcNow.UtcTicks);
            await RfcommFrameCodec.WriteFrameAsync(_send, RfcommFrameType.ExecuteRequest, request);

            var ack = MessagePackSerializer.Deserialize<ExecuteButtonAck>(await ReadAsync(RfcommFrameType.ExecuteAck));
            Assert.True(ack.Accepted, ack.RejectReason);
            return MessagePackSerializer.Deserialize<ActionResultEvent>(await ReadAsync(RfcommFrameType.ActionResult));
        }

        private async Task<byte[]> ReadAsync(RfcommFrameType expected)
        {
            var frame = await RfcommFrameCodec.ReadFrameAsync(_receive).WaitAsync(TimeSpan.FromSeconds(5));
            Assert.NotNull(frame);
            Assert.Equal(expected, frame.Value.FrameType);
            return frame.Value.Payload;
        }
    }
}
