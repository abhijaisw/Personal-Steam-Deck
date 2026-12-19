using Android.Bluetooth;
using Java.Util;
using MessagePack;
using PersonalDeck.Contracts.Messages;
using PersonalDeck.Contracts.Transport;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.Interfaces;
using PersonalDeck.Core.ValueObjects;
using PersonalDeck.Infrastructure.Transport;
using PersonalDeck.Mobile.Services.Connectivity;
using PersonalDeck.Mobile.Services.Security;

namespace PersonalDeck.Mobile.Platforms.Android;

public sealed class BluetoothRfcommTransportChannel : IButtonTransport
{
    // One request/response exchange at a time: the laptop answers frames in order on this single stream.
    private readonly SemaphoreSlim _exchangeGate = new(1, 1);
    private readonly ISecureTokenVault _tokenVault;
    private readonly string _hostId;
    private BluetoothSocket? _socket;
    private Stream? _input;
    private Stream? _output;

    public TransportKind Kind => TransportKind.Bluetooth;
    public ConnectionState State { get; private set; } = ConnectionState.Disconnected;
    public TransportEndpoint? ActiveEndpoint { get; private set; }
    public bool SupportsLowLatencyStreaming => true;

    public BluetoothRfcommTransportChannel(ISecureTokenVault tokenVault, string hostId)
    {
        _tokenVault = tokenVault;
        _hostId = hostId;
    }

    public async Task ConnectAsync(TransportEndpoint endpoint, string? certFingerprintSha256, CancellationToken ct = default)
    {
        try
        {
            await ConnectCoreAsync(endpoint, ct).ConfigureAwait(false);
        }
        catch
        {
            await DisconnectAsync(CancellationToken.None).ConfigureAwait(false);
            throw;
        }
    }

    private async Task ConnectCoreAsync(TransportEndpoint endpoint, CancellationToken ct)
    {
        if (await MainThread.InvokeOnMainThreadAsync(() => Permissions.RequestAsync<BluetoothConnectPermission>()).ConfigureAwait(false)
            != PermissionStatus.Granted)
        {
            throw new UnauthorizedAccessException("Bluetooth permission was not granted.");
        }

        var btAddress = endpoint.BluetoothAddress ?? endpoint.Address;
        var btManager = global::Android.App.Application.Context.GetSystemService(global::Android.Content.Context.BluetoothService) as BluetoothManager;
        var adapter = btManager?.Adapter
            ?? throw new InvalidOperationException("Bluetooth adapter is unavailable.");

        var device = adapter.GetRemoteDevice(btAddress)
            ?? throw new InvalidOperationException($"Paired Bluetooth device '{btAddress}' not found.");

        var token = await _tokenVault.GetTokenAsync(_hostId, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException("No paired device token available.");

        State = ConnectionState.Connecting;
        var uuid = UUID.FromString(RfcommFrameCodec.ServiceUuidString)!;
        _socket = device.CreateRfcommSocketToServiceRecord(uuid)
            ?? throw new InvalidOperationException("Failed to create RFCOMM socket.");

        await _socket.ConnectAsync().ConfigureAwait(false);
        _input = _socket.InputStream;
        _output = _socket.OutputStream;

        await RfcommFrameCodec.WriteFrameAsync(_output!, RfcommFrameType.AuthRequest, new RfcommAuthRequest(token), ct).ConfigureAwait(false);
        var respFrame = await RfcommFrameCodec.ReadFrameAsync(_input!, ct).ConfigureAwait(false);
        if (respFrame is null || respFrame.Value.FrameType != RfcommFrameType.AuthResponse)
            throw new InvalidOperationException("Invalid RFCOMM auth response.");

        var auth = MessagePackSerializer.Deserialize<RfcommAuthResponse>(respFrame.Value.Payload, cancellationToken: ct);
        if (!auth.Authenticated)
            throw new UnauthorizedAccessException(auth.Error ?? "Bluetooth RFCOMM authentication failed.");

        ActiveEndpoint = endpoint;
        State = ConnectionState.Connected;
    }

    public async Task<ActionResultEvent> ExecuteAsync(ExecuteButtonRequest request, CancellationToken ct = default)
    {
        await _exchangeGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await ExchangeAsync(request, ct).ConfigureAwait(false);
        }
        finally
        {
            _exchangeGate.Release();
        }
    }

    private async Task<ActionResultEvent> ExchangeAsync(ExecuteButtonRequest request, CancellationToken ct)
    {
        if (_output is null || _input is null || State != ConnectionState.Connected)
            throw new InvalidOperationException("Bluetooth RFCOMM channel is not connected.");

        await RfcommFrameCodec.WriteFrameAsync(_output, RfcommFrameType.ExecuteRequest, request, ct).ConfigureAwait(false);
        var ackFrame = await RfcommFrameCodec.ReadFrameAsync(_input, ct).ConfigureAwait(false);
        if (ackFrame is null || ackFrame.Value.FrameType != RfcommFrameType.ExecuteAck)
            return new ActionResultEvent(request.CommandId, (int)ExecutionStatus.Failed, 0, DateTimeOffset.UtcNow.UtcTicks, "Missing RFCOMM ack.");

        var ack = MessagePackSerializer.Deserialize<ExecuteButtonAck>(ackFrame.Value.Payload, cancellationToken: ct);
        if (!ack.Accepted)
            return new ActionResultEvent(request.CommandId, ack.StatusCode, 0, ack.ServerReceivedUtcTicks, ack.RejectReason);

        var resultFrame = await RfcommFrameCodec.ReadFrameAsync(_input, ct).ConfigureAwait(false);
        if (resultFrame is null || resultFrame.Value.FrameType != RfcommFrameType.ActionResult)
            return new ActionResultEvent(request.CommandId, (int)ExecutionStatus.Failed, 0, DateTimeOffset.UtcNow.UtcTicks, "Missing RFCOMM result.");

        return MessagePackSerializer.Deserialize<ActionResultEvent>(resultFrame.Value.Payload, cancellationToken: ct);
    }

    public Task DisconnectAsync(CancellationToken ct = default)
    {
        try { _input?.Dispose(); } catch { /* best effort */ }
        try { _output?.Dispose(); } catch { /* best effort */ }
        try { _socket?.Close(); _socket?.Dispose(); } catch { /* best effort */ }
        _input = null;
        _output = null;
        _socket = null;
        ActiveEndpoint = null;
        State = ConnectionState.Disconnected;
        return Task.CompletedTask;
    }

    public async ValueTask DisposeAsync() => await DisconnectAsync().ConfigureAwait(false);
}

/// <summary>Android 12+ needs BLUETOOTH_CONNECT at runtime; older versions use the install-time BLUETOOTH permission.</summary>
internal sealed class BluetoothConnectPermission : Permissions.BasePlatformPermission
{
    public override (string androidPermission, bool isRuntime)[] RequiredPermissions =>
        OperatingSystem.IsAndroidVersionAtLeast(31)
            ? [(global::Android.Manifest.Permission.BluetoothConnect, true)]
            : [];
}
