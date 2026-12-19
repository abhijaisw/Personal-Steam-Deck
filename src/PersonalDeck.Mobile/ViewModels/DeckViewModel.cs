using System.Collections.ObjectModel;
using System.Windows.Input;
using PersonalDeck.Application.Actions;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.Interfaces;
using PersonalDeck.Mobile.Services.Connectivity;
using PersonalDeck.Mobile.Services.Data;

namespace PersonalDeck.Mobile.ViewModels;

public sealed class DeckViewModel : ObservableBase
{
    private readonly MultiHostSignalRManager _connections;
    private readonly MobileProfileCacheService _cache;
    private readonly IDeviceStore _deviceStore;
    private readonly ButtonDebounceGuard _debounce;
    private readonly Stack<DeckFolder> _folderStack = new();

    private LaptopHost? _activeHost;
    private DeckProfile? _activeProfile;
    private string _connectionBadge = "Offline";
    private Color _connectionColor = Color.FromArgb("#475569");
    private string _latencySummary = "-- ms";
    private string _folderBreadcrumb = string.Empty;
    private int _gridRows = 4;
    private int _gridColumns = 3;

    public ObservableCollection<LaptopHost> Hosts { get; } = [];
    public ObservableCollection<DeckProfile> Profiles { get; } = [];
    public ObservableCollection<DeckButtonViewModel> VisibleButtons { get; } = [];

    public LaptopHost? ActiveHost
    {
        get => _activeHost;
        set
        {
            if (SetProperty(ref _activeHost, value) && value is not null)
            {
                _connections.SetActiveHost(value.HostId);
                UpdateConnectionStatus();
            }
        }
    }

    public DeckProfile? ActiveProfile
    {
        get => _activeProfile;
        set
        {
            if (SetProperty(ref _activeProfile, value))
            {
                _folderStack.Clear();
                RebuildGrid();
            }
        }
    }

    public string ConnectionBadge
    {
        get => _connectionBadge;
        private set => SetProperty(ref _connectionBadge, value);
    }

    public Color ConnectionColor
    {
        get => _connectionColor;
        private set => SetProperty(ref _connectionColor, value);
    }

    public string LatencySummary
    {
        get => _latencySummary;
        private set => SetProperty(ref _latencySummary, value);
    }

    public string FolderBreadcrumb
    {
        get => _folderBreadcrumb;
        private set
        {
            if (SetProperty(ref _folderBreadcrumb, value))
                OnPropertyChanged(nameof(IsInFolder));
        }
    }

    public bool IsInFolder => _folderStack.Count > 0;

    public int GridRows { get => _gridRows; private set => SetProperty(ref _gridRows, value); }
    public int GridColumns { get => _gridColumns; private set => SetProperty(ref _gridColumns, value); }

    public ICommand PressButtonCommand { get; }
    public ICommand NavigateBackCommand { get; }
    public ICommand SelectProfileCommand { get; }

    public event Action? GridRebuilt;

    public DeckViewModel(
        MultiHostSignalRManager connections,
        MobileProfileCacheService cache,
        IDeviceStore deviceStore,
        ButtonDebounceGuard debounce)
    {
        _connections = connections;
        _cache = cache;
        _deviceStore = deviceStore;
        _debounce = debounce;

        PressButtonCommand = new Command<DeckButtonViewModel>(async btn => await OnButtonPressedAsync(btn).ConfigureAwait(true));
        NavigateBackCommand = new Command(NavigateBack);
        SelectProfileCommand = new Command<DeckProfile>(p => ActiveProfile = p);

        _connections.HostStateChanged += (hostId, state, endpoint) =>
        {
            if (ActiveHost?.HostId == hostId)
                MainThread.BeginInvokeOnMainThread(UpdateConnectionStatus);

            if (state == ConnectionState.Connected)
            {
                _ = Task.Run(async () =>
                {
                    var session = _connections.Sessions.FirstOrDefault(s => s.Host.HostId == hostId);
                    if (session is not null)
                    {
                        var sync = await session.SyncProfilesAsync(_cache.CachedVersion, _cache.CachedETag).ConfigureAwait(false);
                        if (await _cache.ApplySyncResponseAsync(sync).ConfigureAwait(false))
                            MainThread.BeginInvokeOnMainThread(RefreshProfilesFromCache);
                    }
                });
            }
        };

        _connections.ActiveHostChanged += hostId =>
        {
            MainThread.BeginInvokeOnMainThread(async () =>
            {
                var hosts = await _deviceStore.GetHostsAsync().ConfigureAwait(true);
                Hosts.Clear();
                foreach (var h in hosts)
                    Hosts.Add(h);
                ActiveHost = Hosts.FirstOrDefault(h => h.HostId == hostId) ?? Hosts.FirstOrDefault();
                UpdateConnectionStatus();
            });
        };

        _connections.HostProfilesUpdated += async (hostId, bundle) =>
        {
            if (ActiveHost?.HostId != hostId)
                return;

            await _cache.ApplySyncResponseAsync(new Contracts.Profiles.SyncProfilesResponse(false, bundle)).ConfigureAwait(false);
            MainThread.BeginInvokeOnMainThread(RefreshProfilesFromCache);
        };
    }

    public async Task InitializeAsync()
    {
        await _cache.LoadFromLocalCacheAsync().ConfigureAwait(false);
        var hosts = await _deviceStore.GetHostsAsync().ConfigureAwait(false);

        foreach (var h in hosts)
        {
            _connections.RegisterHost(h);
        }

        MainThread.BeginInvokeOnMainThread(() =>
        {
            Hosts.Clear();
            foreach (var h in hosts)
                Hosts.Add(h);

            ActiveHost ??= Hosts.FirstOrDefault();
            RefreshProfilesFromCache();
            UpdateConnectionStatus();
        });

        _ = Task.Run(async () =>
        {
            await _connections.ConnectAllAsync().ConfigureAwait(false);
            if (_connections.ActiveSession is { State: ConnectionState.Connected } session)
            {
                var sync = await session.SyncProfilesAsync(_cache.CachedVersion, _cache.CachedETag).ConfigureAwait(false);
                if (await _cache.ApplySyncResponseAsync(sync).ConfigureAwait(false))
                    MainThread.BeginInvokeOnMainThread(RefreshProfilesFromCache);
            }
        });
    }

    private void RefreshProfilesFromCache()
    {
        Profiles.Clear();
        foreach (var p in _cache.Profiles)
            Profiles.Add(p);

        // Re-pick by id: the synced copy replaces the old one, so the deck shows the new buttons.
        ActiveProfile = Profiles.FirstOrDefault(p => p.ProfileId == ActiveProfile?.ProfileId) ?? Profiles.FirstOrDefault();
    }

    private void RebuildGrid()
    {
        VisibleButtons.Clear();

        if (ActiveProfile is null)
        {
            FolderBreadcrumb = string.Empty;
            GridRebuilt?.Invoke();
            return;
        }

        GridRows = ActiveProfile.Grid.Rows;
        GridColumns = ActiveProfile.Grid.Columns;

        var buttons = _folderStack.Count > 0
            ? _folderStack.Peek().Buttons
            : ActiveProfile.RootButtons;

        FolderBreadcrumb = _folderStack.Count > 0
            ? string.Join(" / ", _folderStack.Reverse().Select(f => f.Name))
            : string.Empty;

        foreach (var btn in buttons)
            VisibleButtons.Add(new DeckButtonViewModel(btn));

        GridRebuilt?.Invoke();
    }

    private void NavigateBack()
    {
        if (_folderStack.Count > 0)
        {
            _folderStack.Pop();
            RebuildGrid();
        }
    }

    private async Task OnButtonPressedAsync(DeckButtonViewModel? buttonVm)
    {
        if (buttonVm is null || ActiveProfile is null)
            return;

        if (buttonVm.IsFolder)
        {
            var folder = ActiveProfile.Folders.FirstOrDefault(f => f.FolderId == buttonVm.Model.TargetFolderId);
            if (folder is not null)
            {
                _folderStack.Push(folder);
                RebuildGrid();
            }
            return;
        }

        if (buttonVm.IsProfileSwitch)
        {
            var target = Profiles.FirstOrDefault(p => p.ProfileId == buttonVm.Model.TargetProfileId);
            if (target is not null)
                ActiveProfile = target;
            return;
        }

        if (string.IsNullOrWhiteSpace(buttonVm.Model.ActionId))
            return;

        var cachedAction = _cache.GetCachedAction(buttonVm.Model.ActionId);
        var cooldown = cachedAction?.CooldownMs ?? 120;
        if (!_debounce.ShouldAllow(buttonVm.ButtonId, cooldown))
            return;

        try { HapticFeedback.Default.Perform(HapticFeedbackType.Click); } catch { /* optional on emulator */ }

        buttonVm.SetExecuting();
        var cmdId = Guid.NewGuid();
        var result = await _connections.ExecuteOnActiveHostAsync(cmdId, buttonVm.ButtonId, buttonVm.Model.ActionId).ConfigureAwait(true);

        UpdateLatencyDisplay();
        await buttonVm.FlashResultAsync((ExecutionStatus)result.StatusCode).ConfigureAwait(true);
    }

    private void UpdateConnectionStatus()
    {
        var session = _connections.ActiveSession;
        if (session is null)
        {
            ConnectionBadge = "No Laptop Paired";
            ConnectionColor = Color.FromArgb("#475569");
            return;
        }

        var transport = session.ActiveEndpoint?.Kind switch
        {
            TransportKind.Usb => "USB",
            TransportKind.LanWifi => "Wi-Fi",
            TransportKind.Bluetooth => "Bluetooth",
            TransportKind.HybridWifiBluetooth => "Wi-Fi + BT",
            TransportKind.PrivateVpn => "VPN",
            _ => null
        };
        ConnectionBadge = transport is null ? session.State.ToString() : $"{session.State} · {transport}";
        ConnectionColor = session.State switch
        {
            ConnectionState.Connected => Color.FromArgb("#047857"),
            ConnectionState.Connecting or ConnectionState.Reconnecting => Color.FromArgb("#B45309"),
            ConnectionState.Revoked => Color.FromArgb("#B91C1C"),
            _ => Color.FromArgb("#475569")
        };

        UpdateLatencyDisplay();
    }

    private void UpdateLatencyDisplay()
    {
        var session = _connections.ActiveSession;
        if (session is null)
        {
            LatencySummary = "-- ms";
            return;
        }

        var p = session.Latency.GetPercentiles();
        LatencySummary = p.SampleCount == 0
            ? "Ready"
            : $"{p.AckP50Ms:F0} ms ack · {p.CompletionP95Ms:F0} ms done";
    }
}
