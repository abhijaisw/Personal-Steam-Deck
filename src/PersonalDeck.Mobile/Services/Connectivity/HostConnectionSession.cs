using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PersonalDeck.Application.Telemetry;
using PersonalDeck.Contracts.Hubs;
using PersonalDeck.Contracts.Messages;
using PersonalDeck.Contracts.Profiles;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.Interfaces;
using PersonalDeck.Core.ValueObjects;
using PersonalDeck.Mobile.Services.Security;

namespace PersonalDeck.Mobile.Services.Connectivity;

/// <summary>A non-SignalR link to one laptop (Bluetooth RFCOMM) that can run button presses.</summary>
public interface IButtonTransport : ITransportChannel
{
    Task<ActionResultEvent> ExecuteAsync(ExecuteButtonRequest request, CancellationToken ct = default);
}

/// <summary>
/// One paired laptop. Keeps Wi-Fi/USB/VPN (SignalR) and Bluetooth up side by side when both are available:
/// presses use SignalR when it is connected and Bluetooth otherwise, so either link alone is enough.
/// </summary>
public sealed partial class HostConnectionSession : IAsyncDisposable
{
    private sealed record PendingCommand(long SentTimestamp, double AckLatencyMs, TaskCompletionSource<ActionResultEvent> Completion);

    private readonly LaptopHost _host;
    private readonly ISecureTokenVault _tokenVault;
    private readonly ITransportSelector _transportSelector;
    private readonly Func<string, HttpMessageHandler>? _handlerOverride;
    private readonly ILogger _logger;
    private readonly ConcurrentDictionary<Guid, PendingCommand> _pending = new();
    private readonly SemaphoreSlim _connectGate = new(1, 1);
    private readonly IButtonTransport? _bluetooth;
    private readonly TransportEndpoint? _bluetoothEndpoint;

    private HubConnection? _connection;
    private TransportEndpoint? _hubEndpoint;
    private CancellationTokenSource? _disposeCts = new();

    public LaptopHost Host => _host;
    public ConnectionState State { get; private set; } = ConnectionState.Disconnected;
    public TransportEndpoint? ActiveEndpoint { get; private set; }
    public HostStatusSnapshot? LastStatus { get; private set; }
    public LatencyTracker Latency { get; } = new(256);

    public event Action<string, ConnectionState, TransportEndpoint?>? StateChanged;
    public event Action<string, ConfigBundleDto>? ProfilesUpdated;
    public event Action<string, string>? DeviceRevoked;

    public HostConnectionSession(
        LaptopHost host,
        ISecureTokenVault tokenVault,
        ITransportSelector transportSelector,
        ILogger logger,
        Func<string, HttpMessageHandler>? handlerOverride = null,
        Func<IButtonTransport>? bluetoothFactory = null)
    {
        _host = host;
        _tokenVault = tokenVault;
        _transportSelector = transportSelector;
        _logger = logger;
        _handlerOverride = handlerOverride;

        _bluetoothEndpoint = host.Endpoints.FirstOrDefault(e => e.IsEnabled && e.Kind == TransportKind.Bluetooth);
        if (_bluetoothEndpoint is not null && bluetoothFactory is not null)
            _bluetooth = bluetoothFactory();
    }

    private bool IsHubConnected => _connection?.State == HubConnectionState.Connected;

    /// <summary>Wi-Fi/USB is down for a laptop that is still paired. Bluetooth can't tell: it looks connected until a send fails.</summary>
    public bool NeedsReconnect => State != ConnectionState.Revoked && _connection?.State is null or HubConnectionState.Disconnected;
    private bool IsBluetoothConnected => _bluetooth?.State == ConnectionState.Connected;

    public async Task<bool> ConnectAsync(CancellationToken ct = default)
    {
        if (State == ConnectionState.Revoked)
            return false;

        await _connectGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (IsHubConnected && (_bluetooth is null || IsBluetoothConnected))
                return true;

            var token = await _tokenVault.GetTokenAsync(_host.HostId, ct).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(token))
            {
                SetState(ConnectionState.Disconnected, null);
                return false;
            }

            if (!IsHubConnected && !IsBluetoothConnected)
                SetState(ConnectionState.Connecting, null);

            // In parallel: a slow Bluetooth connect must not delay Wi-Fi, and the other way round.
            await Task.WhenAll(
                IsHubConnected ? Task.CompletedTask : ConnectHubAsync(token, ct),
                IsBluetoothConnected ? Task.CompletedTask : ConnectBluetoothAsync(ct)).ConfigureAwait(false);

            UpdateState();
            return State == ConnectionState.Connected;
        }
        finally
        {
            _connectGate.Release();
        }
    }

    public async Task<ActionResultEvent> ExecuteButtonAsync(
        Guid commandId,
        string buttonId,
        string actionId,
        CancellationToken ct = default)
    {
        var request = new ExecuteButtonRequest(commandId, buttonId, actionId, DateTimeOffset.UtcNow.UtcTicks);

        if (IsHubConnected)
        {
            var (result, acknowledged) = await ExecuteOverHubAsync(_connection!, request, ct).ConfigureAwait(false);
            // Never acknowledged: the laptop may not have it. Retrying over Bluetooth with the same CommandId
            // is safe, because the laptop's idempotency check drops a command it has already seen.
            if (acknowledged || _bluetooth is null)
                return result;
        }

        // Bluetooth gets no network-change events, so (re)connect it on demand: the Wi-Fi link may have just died
        // under this press. Wi-Fi is left to SignalR's own reconnect: retrying every Wi-Fi endpoint would stall a press.
        if (_bluetooth is not null && !IsBluetoothConnected && State != ConnectionState.Revoked)
        {
            await _connectGate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                if (!IsBluetoothConnected)
                    await ConnectBluetoothAsync(ct).ConfigureAwait(false);
                UpdateState();
            }
            finally
            {
                _connectGate.Release();
            }
        }

        if (IsBluetoothConnected)
            return await ExecuteOverBluetoothAsync(request, ct).ConfigureAwait(false);

        return new ActionResultEvent(commandId, (int)ExecutionStatus.Failed, 0, DateTimeOffset.UtcNow.UtcTicks, "Not connected to host.");
    }

    private async Task<(ActionResultEvent Result, bool Acknowledged)> ExecuteOverHubAsync(
        HubConnection conn,
        ExecuteButtonRequest request,
        CancellationToken ct)
    {
        var commandId = request.CommandId;
        var tcs = new TaskCompletionSource<ActionResultEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        var sentTs = Stopwatch.GetTimestamp();
        _pending[commandId] = new PendingCommand(sentTs, 0, tcs);

        ExecuteButtonAck ack;
        try
        {
            ack = await conn.InvokeAsync<ExecuteButtonAck>(
                nameof(IPersonalDeckHub.ExecuteButtonAsync),
                request,
                ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _pending.TryRemove(commandId, out _);
            LogExecuteFailed(_logger, _host.HostId, request.ActionId, ex);
            return (new ActionResultEvent(commandId, (int)ExecutionStatus.Failed, 0, DateTimeOffset.UtcNow.UtcTicks, ex.Message), false);
        }

        try
        {

            var ackMs = Stopwatch.GetElapsedTime(sentTs).TotalMilliseconds;

            if (!ack.Accepted)
            {
                _pending.TryRemove(commandId, out _);
                return (new ActionResultEvent(commandId, ack.StatusCode, 0, ack.ServerReceivedUtcTicks, ack.RejectReason), true);
            }

            if (_pending.TryGetValue(commandId, out var entry))
                _pending[commandId] = entry with { AckLatencyMs = ackMs };

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(15));
            return (await tcs.Task.WaitAsync(timeoutCts.Token).ConfigureAwait(false), true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _pending.TryRemove(commandId, out _);
            LogExecuteFailed(_logger, _host.HostId, request.ActionId, ex);
            return (new ActionResultEvent(commandId, (int)ExecutionStatus.Failed, 0, DateTimeOffset.UtcNow.UtcTicks, ex.Message), true);
        }
    }

    private async Task<ActionResultEvent> ExecuteOverBluetoothAsync(ExecuteButtonRequest request, CancellationToken ct)
    {
        try
        {
            return await _bluetooth!.ExecuteAsync(request, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogExecuteFailed(_logger, _host.HostId, request.ActionId, ex);
            // The link is gone or out of step; drop it so the next press reconnects.
            await _bluetooth!.DisconnectAsync(CancellationToken.None).ConfigureAwait(false);
            UpdateState();
            return new ActionResultEvent(request.CommandId, (int)ExecutionStatus.Failed, 0, DateTimeOffset.UtcNow.UtcTicks, ex.Message);
        }
    }

    public async Task<SyncProfilesResponse?> SyncProfilesAsync(long knownVersion, string? knownETag, CancellationToken ct = default)
    {
        var conn = _connection;
        if (conn is null || conn.State != HubConnectionState.Connected)
            return null;

        return await conn.InvokeAsync<SyncProfilesResponse>(
            nameof(IPersonalDeckHub.SyncProfilesAsync),
            new SyncProfilesRequest(knownVersion, knownETag),
            ct).ConfigureAwait(false);
    }

    /// <summary>Companion features (trackpad, monitor, media) run over SignalR only; Bluetooth carries deck presses.</summary>
    public Task<T> InvokeHubAsync<T>(string method, object?[] args, CancellationToken ct = default)
        => RequireHub().InvokeCoreAsync<T>(method, args, ct);

    public Task InvokeHubAsync(string method, object?[] args, CancellationToken ct = default)
        => RequireHub().InvokeCoreAsync(method, args, ct);

    /// <summary>Fire-and-forget: for pointer moves, where waiting for a reply would make the cursor lag.</summary>
    public Task SendHubAsync(string method, object?[] args)
        => RequireHub().SendCoreAsync(method, args);

    private HubConnection RequireHub()
    {
        var conn = _connection;
        return conn is { State: HubConnectionState.Connected }
            ? conn
            : throw new InvalidOperationException("This needs the laptop over Wi-Fi or USB. Bluetooth only carries deck buttons.");
    }

    public async Task DisconnectAsync()
    {
        if (_connection is not null)
        {
            try { await _connection.StopAsync().ConfigureAwait(false); } catch { /* best effort */ }
            await _connection.DisposeAsync().ConfigureAwait(false);
            _connection = null;
        }

        if (_bluetooth is not null)
            await _bluetooth.DisconnectAsync().ConfigureAwait(false);

        SetState(ConnectionState.Disconnected, null);
    }

    private async Task ConnectHubAsync(string token, CancellationToken ct)
    {
        var orderedEndpoints = _transportSelector.OrderEndpoints(_host.Endpoints, _host.PreferredTransport);
        foreach (var endpoint in orderedEndpoints)
        {
            if (endpoint.Kind is TransportKind.Bluetooth or TransportKind.HybridWifiBluetooth)
                continue; // Bluetooth runs over RFCOMM, not SignalR

            if (await TryConnectEndpointAsync(endpoint, token, ct).ConfigureAwait(false))
            {
                _hubEndpoint = endpoint;
                return;
            }
        }
    }

    private async Task ConnectBluetoothAsync(CancellationToken ct)
    {
        if (_bluetooth is null || _bluetoothEndpoint is null)
            return;

        try
        {
            // An unreachable laptop can hold an RFCOMM connect for ~12 s; cap it.
            await _bluetooth.ConnectAsync(_bluetoothEndpoint, _host.CertFingerprintSha256, ct)
                .WaitAsync(TimeSpan.FromSeconds(8), ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            LogEndpointFailed(_logger, _host.HostId, TransportKind.Bluetooth, ex.Message);
            await _bluetooth.DisconnectAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    /// <summary>Connected while either link is up; SignalR is reported first because presses prefer it.</summary>
    private void UpdateState()
    {
        if (State == ConnectionState.Revoked)
            return;

        if (IsHubConnected)
            SetState(ConnectionState.Connected, _hubEndpoint);
        else if (IsBluetoothConnected)
            SetState(ConnectionState.Connected, _bluetooth!.ActiveEndpoint);
        else if (_connection?.State == HubConnectionState.Reconnecting)
            SetState(ConnectionState.Reconnecting, _hubEndpoint);
        else
            SetState(ConnectionState.Disconnected, null);
    }

    private async Task<bool> TryConnectEndpointAsync(TransportEndpoint endpoint, string token, CancellationToken ct)
    {
        var uri = new Uri(endpoint.ToWebSocketUri(DeckProtocolConstants.HubRoute));
        HubConnection? candidate = null;

        try
        {
            candidate = new HubConnectionBuilder()
                .WithUrl(uri, opts =>
                {
                    opts.Transports = HttpTransportType.WebSockets;
                    opts.SkipNegotiation = true;
                    opts.AccessTokenProvider = () => Task.FromResult<string?>(token);
                    opts.HttpMessageHandlerFactory = _ => _handlerOverride is not null
                        ? _handlerOverride(_host.CertFingerprintSha256)
                        : PinnedTlsHandlerFactory.CreatePinnedHandler(_host.CertFingerprintSha256);
                    opts.WebSocketConfiguration = wsOpts =>
                    {
                        wsOpts.RemoteCertificateValidationCallback = (_, cert, _, _) =>
                        {
                            if (cert is null)
                                return false;
                            var x509 = cert as X509Certificate2 ?? new X509Certificate2(cert);
                            return PersonalDeck.Infrastructure.Security.TlsCertificateManager.VerifyPinnedFingerprint(
                                x509, _host.CertFingerprintSha256);
                        };
                    };
                })
                .AddMessagePackProtocol()
                .WithAutomaticReconnect([TimeSpan.Zero, TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5)])
                .Build();

            candidate.KeepAliveInterval = TimeSpan.FromSeconds(10);
            candidate.ServerTimeout = TimeSpan.FromSeconds(30);

            WireHubEvents(candidate);

            using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            connectCts.CancelAfter(TimeSpan.FromSeconds(4));
            await candidate.StartAsync(connectCts.Token).ConfigureAwait(false);

            _connection = candidate;
            return true;
        }
        catch (Exception ex)
        {
            LogEndpointFailed(_logger, _host.HostId, endpoint.Kind, ex.Message);
            if (candidate is not null)
            {
                try { await candidate.DisposeAsync().ConfigureAwait(false); } catch { /* best effort */ }
            }
            return false;
        }
    }

    private void WireHubEvents(HubConnection conn)
    {
        conn.On<ActionResultEvent>(nameof(IPersonalDeckClient.OnActionCompleted), evt =>
        {
            if (_pending.TryRemove(evt.CommandId, out var pending))
            {
                var completionMs = Stopwatch.GetElapsedTime(pending.SentTimestamp).TotalMilliseconds;
                Latency.Record(new LatencySampleDto(evt.CommandId, pending.AckLatencyMs, completionMs, evt.ExecutionDurationMs));
                pending.Completion.TrySetResult(evt);
            }
        });

        conn.On<HostStatusSnapshot>(nameof(IPersonalDeckClient.OnHostStatusChanged), status =>
        {
            LastStatus = status;
        });

        conn.On<ConfigBundleDto>(nameof(IPersonalDeckClient.OnProfilesUpdated), bundle =>
        {
            ProfilesUpdated?.Invoke(_host.HostId, bundle);
        });

        conn.On<string>(nameof(IPersonalDeckClient.OnDeviceRevoked), async reason =>
        {
            SetState(ConnectionState.Revoked, null);
            if (_bluetooth is not null)
                await _bluetooth.DisconnectAsync().ConfigureAwait(false);
            DeviceRevoked?.Invoke(_host.HostId, reason);
        });

        // While SignalR is down, Bluetooth (if connected) keeps the laptop usable, so recompute instead of overwriting.
        conn.Reconnecting += _ =>
        {
            UpdateState();
            return Task.CompletedTask;
        };

        conn.Reconnected += _ =>
        {
            UpdateState();
            return Task.CompletedTask;
        };

        conn.Closed += _ =>
        {
            UpdateState();
            return Task.CompletedTask;
        };
    }

    private void SetState(ConnectionState state, TransportEndpoint? endpoint)
    {
        State = state;
        ActiveEndpoint = endpoint;
        StateChanged?.Invoke(_host.HostId, state, endpoint);
    }

    public async ValueTask DisposeAsync()
    {
        _disposeCts?.Cancel();
        _disposeCts?.Dispose();
        _disposeCts = null;
        await DisconnectAsync().ConfigureAwait(false);
        _connectGate.Dispose();
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Failed connecting host {HostId} over {Transport}: {Reason}")]
    private static partial void LogEndpointFailed(ILogger logger, string hostId, TransportKind transport, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "ExecuteButton failed for host {HostId} action {ActionId}")]
    private static partial void LogExecuteFailed(ILogger logger, string hostId, string actionId, Exception ex);
}
