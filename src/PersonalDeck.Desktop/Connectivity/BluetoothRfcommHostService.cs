using System.Globalization;
using System.Runtime.Versioning;
using MessagePack;
using Microsoft.Extensions.Options;
using PersonalDeck.Application.Actions;
using PersonalDeck.Application.Pairing;
using PersonalDeck.Contracts.Messages;
using PersonalDeck.Contracts.Transport;
using PersonalDeck.Core.Interfaces;
using PersonalDeck.Desktop.Configuration;
using PersonalDeck.Desktop.Hubs;
using PersonalDeck.Desktop.Security;
using PersonalDeck.Infrastructure.Transport;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Networking.Sockets;

namespace PersonalDeck.Desktop.Connectivity;

[SupportedOSPlatform("windows10.0.19041.0")]
public sealed partial class BluetoothRfcommHostService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ITokenIssuer _tokenIssuer;
    private readonly HubConnectionRegistry _registry;
    private readonly IOptions<DesktopAgentOptions> _options;
    private readonly ILogger<BluetoothRfcommHostService> _logger;

    private RfcommServiceProvider? _provider;
    private StreamSocketListener? _listener;

    public BluetoothRfcommHostService(
        IServiceScopeFactory scopeFactory,
        ITokenIssuer tokenIssuer,
        HubConnectionRegistry registry,
        IOptions<DesktopAgentOptions> options,
        ILogger<BluetoothRfcommHostService> logger)
    {
        _scopeFactory = scopeFactory;
        _tokenIssuer = tokenIssuer;
        _registry = registry;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            var serviceId = RfcommServiceId.FromUuid(Guid.Parse(RfcommFrameCodec.ServiceUuidString));
            _provider = await RfcommServiceProvider.CreateAsync(serviceId);
            _listener = new StreamSocketListener();
            _listener.ConnectionReceived += (sender, args) => { _ = HandleSocketAsync(args.Socket, stoppingToken); };

            await _listener.BindServiceNameAsync(
                _provider.ServiceId.AsString(),
                SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication);

            _provider.StartAdvertising(_listener, true);

            var adapter = await BluetoothAdapter.GetDefaultAsync();
            if (adapter is not null)
                HostIdentityAndCertProvider.AdvertisedBluetoothAddress = FormatAddress(adapter.BluetoothAddress);

            LogRfcommListening(_logger, HostIdentityAndCertProvider.AdvertisedBluetoothAddress ?? "unknown");

            await Task.Delay(Timeout.Infinite, stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown
        }
        catch (Exception ex)
        {
            LogRfcommUnavailable(_logger, ex.Message);
        }
        finally
        {
            HostIdentityAndCertProvider.AdvertisedBluetoothAddress = null;
            try { _provider?.StopAdvertising(); } catch { /* best effort */ }
            _listener?.Dispose();
        }
    }

    /// <summary>Formats a 48-bit Bluetooth address the way Android's BluetoothAdapter.GetRemoteDevice expects it.</summary>
    public static string FormatAddress(ulong address)
        => string.Join(':', Enumerable.Range(0, 6)
            .Select(i => ((address >> (8 * (5 - i))) & 0xFF).ToString("X2", CultureInfo.InvariantCulture)));

    private async Task HandleSocketAsync(StreamSocket socket, CancellationToken ct)
    {
        using (socket)
        {
            await using var readStream = socket.InputStream.AsStreamForRead();
            await using var writeStream = socket.OutputStream.AsStreamForWrite();
            await ServeClientAsync(readStream, writeStream, socket.Dispose, ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Serves one Bluetooth client: token auth, then button presses. Follows the same rules as SignalR clients:
    /// it is listed in <see cref="HubConnectionRegistry"/> so revoking the device closes it, and every action
    /// runs under the configured execution timeout.
    /// </summary>
    public async Task ServeClientAsync(Stream readStream, Stream writeStream, Action abortConnection, CancellationToken ct)
    {
        var connectionId = $"bt-{Guid.NewGuid():N}";
        string? deviceId = null;

        try
        {
            var authFrame = await RfcommFrameCodec.ReadFrameAsync(readStream, ct).ConfigureAwait(false);
            if (authFrame is null || authFrame.Value.FrameType != RfcommFrameType.AuthRequest)
                return;

            var authReq = MessagePackSerializer.Deserialize<RfcommAuthRequest>(authFrame.Value.Payload, cancellationToken: ct);
            var tokenHash = _tokenIssuer.ComputeTokenHash(authReq.DeviceToken);

            using (var authScope = _scopeFactory.CreateScope())
            {
                var deviceStore = authScope.ServiceProvider.GetRequiredService<IDeviceStore>();
                var device = await deviceStore.FindByTokenHashAsync(tokenHash, ct).ConfigureAwait(false);
                if (device is null || device.IsRevoked)
                {
                    await RfcommFrameCodec.WriteFrameAsync(
                        writeStream, RfcommFrameType.AuthResponse,
                        new RfcommAuthResponse(false, null, "Invalid or revoked device token."), ct).ConfigureAwait(false);
                    return;
                }

                deviceId = device.DeviceId;
            }

            _registry.Register(deviceId, connectionId, abortConnection);

            await RfcommFrameCodec.WriteFrameAsync(
                writeStream, RfcommFrameType.AuthResponse,
                new RfcommAuthResponse(true, deviceId, null), ct).ConfigureAwait(false);

            while (!ct.IsCancellationRequested)
            {
                var frame = await RfcommFrameCodec.ReadFrameAsync(readStream, ct).ConfigureAwait(false);
                if (frame is null || _registry.IsRevoked(deviceId))
                    break;

                if (frame.Value.FrameType == RfcommFrameType.ExecuteRequest)
                {
                    var req = MessagePackSerializer.Deserialize<ExecuteButtonRequest>(frame.Value.Payload, cancellationToken: ct);
                    using var execScope = _scopeFactory.CreateScope();
                    var dispatch = execScope.ServiceProvider.GetRequiredService<ActionDispatchService>();

                    var ack = await dispatch.ValidateAndAcceptAsync(req, ct).ConfigureAwait(false);
                    await RfcommFrameCodec.WriteFrameAsync(writeStream, RfcommFrameType.ExecuteAck, ack, ct).ConfigureAwait(false);

                    if (ack.Accepted)
                    {
                        var res = await dispatch.ExecuteAcceptedWithTimeoutAsync(req, _options.Value.ExecutionTimeoutMs, ct).ConfigureAwait(false);
                        await RfcommFrameCodec.WriteFrameAsync(writeStream, RfcommFrameType.ActionResult, res, ct).ConfigureAwait(false);
                    }
                }
                else if (frame.Value.FrameType == RfcommFrameType.Ping)
                {
                    var ts = MessagePackSerializer.Deserialize<long>(frame.Value.Payload, cancellationToken: ct);
                    await RfcommFrameCodec.WriteFrameAsync(writeStream, RfcommFrameType.Pong, ts, ct).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Shutdown
        }
        catch (Exception ex)
        {
            // Includes the socket being disposed by a revoke while a read is pending.
            LogRfcommClientError(_logger, ex.Message);
        }
        finally
        {
            if (deviceId is not null)
                _registry.Unregister(deviceId, connectionId);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Bluetooth RFCOMM service advertising for PersonalDeck at {Address}")]
    private static partial void LogRfcommListening(ILogger logger, string address);

    [LoggerMessage(Level = LogLevel.Information, Message = "Bluetooth RFCOMM host not started: {Reason}")]
    private static partial void LogRfcommUnavailable(ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Bluetooth RFCOMM client disconnected: {Reason}")]
    private static partial void LogRfcommClientError(ILogger logger, string reason);
}
