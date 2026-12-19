using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using PersonalDeck.Contracts.Messages;
using PersonalDeck.Contracts.Profiles;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.Interfaces;
using PersonalDeck.Core.ValueObjects;
using PersonalDeck.Mobile.Services.Security;

namespace PersonalDeck.Mobile.Services.Connectivity;

public sealed class MultiHostSignalRManager : IAsyncDisposable
{
    private readonly ConcurrentDictionary<string, HostConnectionSession> _sessions = new(StringComparer.Ordinal);
    private readonly ISecureTokenVault _tokenVault;
    private readonly ITransportSelector _transportSelector;
    private readonly ILogger<MultiHostSignalRManager> _logger;
    private readonly Func<string, HttpMessageHandler>? _handlerOverride;
    private readonly Func<string, IButtonTransport>? _bluetoothFactory;

    public string? ActiveHostId { get; private set; }

    public event Action<string, ConnectionState, TransportEndpoint?>? HostStateChanged;
    public event Action<string, ConfigBundleDto>? HostProfilesUpdated;
    public event Action<string, string>? HostDeviceRevoked;
    public event Action<string?>? ActiveHostChanged;

    public MultiHostSignalRManager(
        ISecureTokenVault tokenVault,
        ITransportSelector transportSelector,
        ILogger<MultiHostSignalRManager> logger,
        Func<string, HttpMessageHandler>? handlerOverride = null,
        Func<string, IButtonTransport>? bluetoothFactory = null)
    {
        _tokenVault = tokenVault;
        _transportSelector = transportSelector;
        _logger = logger;
        _handlerOverride = handlerOverride;
        _bluetoothFactory = bluetoothFactory;
    }

    public HostConnectionSession? ActiveSession
        => ActiveHostId is not null && _sessions.TryGetValue(ActiveHostId, out var s) ? s : null;

    public IReadOnlyCollection<HostConnectionSession> Sessions => _sessions.Values.ToArray();

    public void RegisterHost(LaptopHost host, bool setActive = false)
    {
        var session = _sessions.GetOrAdd(host.HostId, _ =>
        {
            var created = new HostConnectionSession(
                host, _tokenVault, _transportSelector, _logger, _handlerOverride,
                _bluetoothFactory is null ? null : () => _bluetoothFactory(host.HostId));
            created.StateChanged += (id, state, ep) => HostStateChanged?.Invoke(id, state, ep);
            created.ProfilesUpdated += (id, bundle) => HostProfilesUpdated?.Invoke(id, bundle);
            created.DeviceRevoked += (id, reason) => HostDeviceRevoked?.Invoke(id, reason);
            return created;
        });

        if (setActive || ActiveHostId is null)
            SetActiveHost(session.Host.HostId);
    }

    public bool SetActiveHost(string hostId)
    {
        if (!_sessions.ContainsKey(hostId))
            return false;

        if (ActiveHostId == hostId)
            return true; // already active: raising the event again lets DeckViewModel's handler re-enter forever

        ActiveHostId = hostId;
        ActiveHostChanged?.Invoke(hostId);
        return true;
    }

    public async Task ConnectAllAsync(CancellationToken ct = default)
    {
        var tasks = _sessions.Values.Select(s => s.ConnectAsync(ct));
        await Task.WhenAll(tasks).ConfigureAwait(false);
    }

    public Task<ActionResultEvent> ExecuteOnActiveHostAsync(
        Guid commandId,
        string buttonId,
        string actionId,
        CancellationToken ct = default)
    {
        var active = ActiveSession;
        if (active is null)
        {
            return Task.FromResult(new ActionResultEvent(
                commandId,
                (int)ExecutionStatus.Failed,
                0,
                DateTimeOffset.UtcNow.UtcTicks,
                "No active laptop selected."));
        }

        return active.ExecuteButtonAsync(commandId, buttonId, actionId, ct);
    }

    public async Task RemoveHostAsync(string hostId)
    {
        if (_sessions.TryRemove(hostId, out var session))
        {
            await session.DisposeAsync().ConfigureAwait(false);
        }

        await _tokenVault.DeleteTokenAsync(hostId).ConfigureAwait(false);

        if (ActiveHostId == hostId)
        {
            ActiveHostId = _sessions.Keys.FirstOrDefault();
            ActiveHostChanged?.Invoke(ActiveHostId);
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var session in _sessions.Values)
        {
            await session.DisposeAsync().ConfigureAwait(false);
        }
        _sessions.Clear();
    }
}
