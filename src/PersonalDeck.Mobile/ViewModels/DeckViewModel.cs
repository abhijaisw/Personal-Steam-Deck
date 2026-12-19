using System.Collections.ObjectModel;
using System.Windows.Input;
using PersonalDeck.Application.Actions;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.Interfaces;
using PersonalDeck.Mobile.Services.Connectivity;
using PersonalDeck.Mobile.Services.Data;
using PersonalDeck.Mobile.Services.Platform;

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
    private bool _isEditing;
    private readonly TaskCompletionSource _initialized = new(TaskCreationOptions.RunContinuationsAsynchronously);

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

    /// <summary>The folder being shown, or null at the top level of the profile.</summary>
    public string? ActiveFolderId => _folderStack.Count > 0 ? _folderStack.Peek().FolderId : null;

    /// <summary>In edit mode a tap opens the button editor instead of pressing, and empty spots can be filled.</summary>
    public bool IsEditing
    {
        get => _isEditing;
        set
        {
            if (SetProperty(ref _isEditing, value))
            {
                OnPropertyChanged(nameof(EditText));
                GridRebuilt?.Invoke();
            }
        }
    }

    public string EditText => IsEditing ? "Done" : "Edit";

    /// <summary>Actions this laptop allows, for the button editor.</summary>
    public IReadOnlyList<DeckAction> AvailableActions => _cache.Actions;

    public int GridRows { get => _gridRows; private set => SetProperty(ref _gridRows, value); }
    public int GridColumns { get => _gridColumns; private set => SetProperty(ref _gridColumns, value); }

    public ICommand PressButtonCommand { get; }
    public ICommand NavigateBackCommand { get; }
    public ICommand SelectProfileCommand { get; }
    public ICommand ToggleEditCommand { get; }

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
        ToggleEditCommand = new Command(() => IsEditing = !IsEditing);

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
                        await WakeTargets.RememberAsync(session).ConfigureAwait(false);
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
            _initialized.TrySetResult();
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

    /// <summary>Pulls the latest profiles from the laptop now, e.g. right after this phone edited a button.</summary>
    public async Task RefreshFromLaptopAsync()
    {
        if (_connections.ActiveSession is not { } session)
            return;

        var sync = await session.SyncProfilesAsync(_cache.CachedVersion, _cache.CachedETag).ConfigureAwait(false);
        if (await _cache.ApplySyncResponseAsync(sync).ConfigureAwait(false))
            MainThread.BeginInvokeOnMainThread(RefreshProfilesFromCache);
    }

    /// <summary>Runs a button from a home-screen shortcut: waits for the app to load and connect, then presses it.</summary>
    public async Task PressFromShortcutAsync(string hostId, string profileId, string buttonId)
    {
        await _initialized.Task.WaitAsync(TimeSpan.FromSeconds(15)).ConfigureAwait(true);

        var host = Hosts.FirstOrDefault(h => h.HostId == hostId);
        var profile = Profiles.FirstOrDefault(p => p.ProfileId == profileId);
        var button = profile?.RootButtons.Concat(profile.Folders.SelectMany(f => f.Buttons)).FirstOrDefault(b => b.ButtonId == buttonId);
        if (host is null || profile is null || button is null)
            return; // the laptop or button was removed since the shortcut was made

        IsEditing = false;
        ActiveHost = host;
        ActiveProfile = profile;
        var buttonVm = VisibleButtons.FirstOrDefault(b => b.ButtonId == buttonId) ?? new DeckButtonViewModel(button);

        for (int i = 0; i < 40 && _connections.ActiveSession?.State != ConnectionState.Connected; i++)
            await Task.Delay(250).ConfigureAwait(true);

        await OnButtonPressedAsync(buttonVm).ConfigureAwait(true);
    }

    private void RefreshProfilesFromCache()
    {
        var openFolders = _folderStack.Reverse().Select(f => f.FolderId).ToList();
        var (profile, folders) = ProfileSelection.Repick(_cache.Profiles, ActiveProfile?.ProfileId, openFolders);

        Profiles.Clear();
        foreach (var p in _cache.Profiles)
            Profiles.Add(p);

        ActiveProfile = profile; // clears the folder stack when the profile changes
        if (folders.Count > 0 && _folderStack.Count == 0)
        {
            foreach (var folder in folders)
                _folderStack.Push(folder);
            RebuildGrid();
        }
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
