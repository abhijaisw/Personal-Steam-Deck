using System.Collections.ObjectModel;
using System.Windows.Input;
using PersonalDeck.Contracts.Messages;
using PersonalDeck.Mobile.Services.Connectivity;

namespace PersonalDeck.Mobile.ViewModels;

/// <summary>Refreshes from the laptop on a timer, only while its page is on screen.</summary>
public abstract class PollingViewModel(TimeSpan interval) : ObservableBase, IDisposable
{
    private CancellationTokenSource? _cts;
    private string _status = string.Empty;
    private bool _statusFromPoll;

    public string Status
    {
        get => _status;
        protected set
        {
            _statusFromPoll = false;
            SetStatus(value);
        }
    }

    public bool HasStatus => !string.IsNullOrEmpty(_status);

    /// <summary>Set by App.OnSleep/OnResume: pages get no OnDisappearing when the whole app goes to the background.</summary>
    public static bool IsAppInBackground { get; set; }

    private void SetStatus(string value)
    {
        if (SetProperty(ref _status, value, nameof(Status)))
            OnPropertyChanged(nameof(HasStatus));
    }

    public void Start()
    {
        Stop();
        var cts = _cts = new CancellationTokenSource();
        _ = PollAsync(cts.Token);
    }

    public void Stop()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
    }

    public virtual void Dispose()
    {
        Stop();
        GC.SuppressFinalize(this);
    }

    protected abstract Task RefreshAsync(CancellationToken ct);

    private async Task PollAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(interval);
        do
        {
            if (IsAppInBackground)
                continue;
            try
            {
                await RefreshAsync(ct);
                if (_statusFromPoll)
                {
                    // A refresh only clears its own earlier error, not a message from the user's last action.
                    _statusFromPoll = false;
                    SetStatus(string.Empty);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                SetStatus(CompanionClient.Describe(ex));
                _statusFromPoll = true;
            }
        }
        while (await WaitAsync(timer, ct));
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try { return await timer.WaitForNextTickAsync(ct); }
        catch (OperationCanceledException) { return false; }
    }

    /// <summary>Runs a user action, showing its failure in <see cref="Status"/> instead of crashing.</summary>
    protected async Task TryAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            Status = CompanionClient.Describe(ex);
        }
    }
}

public sealed record DiskRow(string Name, string Detail, double Fraction);
public sealed record ProcessRow(string Name, string Detail);

public sealed class MonitorViewModel : PollingViewModel
{
    private readonly CompanionClient _client;
    private SystemStatsDto? _stats;

    public MonitorViewModel(CompanionClient client) : base(TimeSpan.FromSeconds(1.5))
    {
        _client = client;
        PowerCommand = new Command<string>(async action => await PowerAsync(action));
    }

    public ObservableCollection<DiskRow> Disks { get; } = [];
    public ObservableCollection<ProcessRow> TopProcesses { get; } = [];
    public ICommand PowerCommand { get; }

    public bool HasStats => _stats is not null;
    public string Cpu => _stats is null ? "–" : $"{_stats.CpuPercent:0}%";
    public double CpuFraction => (_stats?.CpuPercent ?? 0) / 100;
    public string Memory => _stats is null ? "–" : $"{_stats.MemoryUsedGb:0.0} / {_stats.MemoryTotalGb:0} GB";
    public double MemoryFraction => _stats is { MemoryTotalGb: > 0 } s ? s.MemoryUsedGb / s.MemoryTotalGb : 0;
    public string Gpu => _stats is null ? "–" : _stats.GpuPercent is { } gpu ? $"{gpu:0}%" : "n/a";
    public double GpuFraction => (_stats?.GpuPercent ?? 0) / 100;
    public string NetworkDown => _stats is null ? "↓ –" : $"↓ {FormatRate(_stats.NetworkDownKbps)}";
    public string NetworkUp => _stats is null ? "↑ –" : $"↑ {FormatRate(_stats.NetworkUpKbps)}";

    protected override async Task RefreshAsync(CancellationToken ct)
    {
        _stats = await _client.GetSystemStatsAsync(ct);

        Replace(Disks, _stats.Disks.Select(d => new DiskRow(
            d.Name, $"{d.UsedGb:0} of {d.TotalGb:0} GB used", d.TotalGb > 0 ? d.UsedGb / d.TotalGb : 0)));
        Replace(TopProcesses, _stats.TopProcesses.Select(p => new ProcessRow(
            p.Name, $"{p.CpuPercent:0.0}% CPU · {p.MemoryMb:0} MB")));

        foreach (var name in new[] { nameof(HasStats), nameof(Cpu), nameof(CpuFraction), nameof(Memory), nameof(MemoryFraction), nameof(Gpu), nameof(GpuFraction), nameof(NetworkDown), nameof(NetworkUp) })
            OnPropertyChanged(name);
    }

    private async Task PowerAsync(string? name)
    {
        if (!Enum.TryParse<PowerAction>(name, out var action))
            return;

        // Locking is harmless; anything that ends the session asks first.
        if (action != PowerAction.Lock)
        {
            var verb = action switch { PowerAction.Sleep => "Sleep", PowerAction.Restart => "Restart", _ => "Shut down" };
            var page = Shell.Current;
            if (page is null || !await page.DisplayAlertAsync($"{verb} the laptop?", "Unsaved work on the laptop may be lost.", verb, "Cancel"))
                return;
        }

        await TryAsync(() => _client.PowerAsync(action));
    }

    private static string FormatRate(double kbps) => kbps >= 1000 ? $"{kbps / 1000:0.0} Mbps" : $"{kbps:0} kbps";

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items)
            target.Add(item);
    }
}

public sealed class MediaViewModel : PollingViewModel
{
    private static readonly TimeSpan LocalEditGrace = TimeSpan.FromSeconds(2);

    private readonly CompanionClient _client;
    private MediaStateDto? _state;
    private double _volume;
    private bool _isMuted, _isMicMuted, _applyingServerState;
    private DateTime _lastLocalEdit;
    private CancellationTokenSource? _volumeDebounce;

    public MediaViewModel(CompanionClient client) : base(TimeSpan.FromSeconds(2))
    {
        _client = client;
        PlayPauseCommand = new Command(async () => await TryAsync(() => _client.SendMediaCommandAsync(MediaCommand.PlayPause)));
        NextCommand = new Command(async () => await TryAsync(() => _client.SendMediaCommandAsync(MediaCommand.Next)));
        PreviousCommand = new Command(async () => await TryAsync(() => _client.SendMediaCommandAsync(MediaCommand.Previous)));
    }

    public ICommand PlayPauseCommand { get; }
    public ICommand NextCommand { get; }
    public ICommand PreviousCommand { get; }

    public string Title => _state?.Title ?? "Nothing playing";
    public string Artist => _state?.Artist ?? string.Empty;
    public string Source => _state?.SourceApp is { } app ? $"from {ShortAppName(app)}" : string.Empty;
    public string PlayPauseText => _state?.IsPlaying == true ? "Pause" : "Play";
    public string VolumeText => $"{_volume:0}%";

    public double Volume
    {
        get => _volume;
        set
        {
            if (!SetProperty(ref _volume, Math.Round(value)))
                return;
            OnPropertyChanged(nameof(VolumeText));
            if (!_applyingServerState)
                _ = SendVolumeSoonAsync((int)_volume);
        }
    }

    public bool IsMuted
    {
        get => _isMuted;
        set
        {
            if (SetProperty(ref _isMuted, value) && !_applyingServerState)
                LocalEdit(() => _client.SetMutedAsync(value));
        }
    }

    public bool IsMicMuted
    {
        get => _isMicMuted;
        set
        {
            if (SetProperty(ref _isMicMuted, value) && !_applyingServerState)
                LocalEdit(() => _client.SetMicMutedAsync(value));
        }
    }

    protected override async Task RefreshAsync(CancellationToken ct)
    {
        _state = await _client.GetMediaStateAsync(ct);
        foreach (var name in new[] { nameof(Title), nameof(Artist), nameof(Source), nameof(PlayPauseText) })
            OnPropertyChanged(name);

        // Don't fight a slider or switch the user just moved: the laptop may not have applied it yet.
        if (DateTime.UtcNow - _lastLocalEdit < LocalEditGrace)
            return;

        _applyingServerState = true;
        try
        {
            Volume = _state.VolumePercent;
            IsMuted = _state.IsMuted;
            IsMicMuted = _state.IsMicMuted;
        }
        finally
        {
            _applyingServerState = false;
        }
    }

    public override void Dispose()
    {
        _volumeDebounce?.Dispose();
        base.Dispose();
    }

    private void LocalEdit(Func<Task> send)
    {
        _lastLocalEdit = DateTime.UtcNow;
        _ = TryAsync(send);
    }

    /// <summary>A slider drag fires many changes; send only where the finger settles.</summary>
    private async Task SendVolumeSoonAsync(int percent)
    {
        _lastLocalEdit = DateTime.UtcNow;
        _volumeDebounce?.Cancel();
        _volumeDebounce?.Dispose();
        var cts = _volumeDebounce = new CancellationTokenSource();
        try
        {
            await Task.Delay(150, cts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await TryAsync(() => _client.SetVolumeAsync(percent));
    }

    // "Spotify.exe" or "Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic" -> a readable name.
    private static string ShortAppName(string id)
    {
        var name = id.Split('!')[^1];
        name = name.Split('.')[^1] is { Length: > 2 } last && !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? last : name;
        return name.Replace(".exe", string.Empty, StringComparison.OrdinalIgnoreCase);
    }
}

public sealed class TrackpadViewModel : PollingViewModel
{
    private const double Sensitivity = 1.6;
    private const double ScrollPerDp = 4;

    private readonly CompanionClient _client;
    private double _carryX, _carryY, _scrollCarry;
    private int _pendingDx, _pendingDy;
    private bool _flushing, _isRemoteControlEnabled = true, _isDragging;
    private string _typedText = string.Empty;

    // Only polls whether remote control is on, so the page can say why nothing moves.
    public TrackpadViewModel(CompanionClient client) : base(TimeSpan.FromSeconds(5))
    {
        _client = client;
        LeftClickCommand = new Command(async () => await TryAsync(() => _client.MouseButtonAsync(MouseButtonKind.Left, MouseButtonAction.Click)));
        RightClickCommand = new Command(async () => await TryAsync(() => _client.MouseButtonAsync(MouseButtonKind.Right, MouseButtonAction.Click)));
        DoubleClickCommand = new Command(async () => await TryAsync(async () =>
        {
            await _client.MouseButtonAsync(MouseButtonKind.Left, MouseButtonAction.Click);
            await _client.MouseButtonAsync(MouseButtonKind.Left, MouseButtonAction.Click);
        }));
        ToggleDragCommand = new Command(async () => await ToggleDragAsync());
        SendKeysCommand = new Command<string>(async keys => await TryAsync(() => _client.SendKeysAsync(keys)));
        SendTextCommand = new Command(async () => await SendTextAsync());
        PushClipboardCommand = new Command(async () => await TryAsync(PushClipboardAsync));
        PullClipboardCommand = new Command(async () => await TryAsync(PullClipboardAsync));
    }

    public ICommand LeftClickCommand { get; }
    public ICommand RightClickCommand { get; }
    public ICommand DoubleClickCommand { get; }
    public ICommand ToggleDragCommand { get; }
    public ICommand SendKeysCommand { get; }
    public ICommand SendTextCommand { get; }
    public ICommand PushClipboardCommand { get; }
    public ICommand PullClipboardCommand { get; }

    public bool IsRemoteControlEnabled
    {
        get => _isRemoteControlEnabled;
        private set
        {
            if (SetProperty(ref _isRemoteControlEnabled, value))
                OnPropertyChanged(nameof(IsRemoteControlDisabled));
        }
    }

    public bool IsRemoteControlDisabled => !_isRemoteControlEnabled;
    public string DragText => _isDragging ? "Release" : "Hold";

    public string TypedText
    {
        get => _typedText;
        set => SetProperty(ref _typedText, value);
    }

    protected override async Task RefreshAsync(CancellationToken ct)
        => IsRemoteControlEnabled = await _client.IsRemoteControlEnabledAsync(ct);

    /// <summary>Finger movement in dp. Faster swipes move further, like a laptop touchpad.</summary>
    public void Move(double dx, double dy)
    {
        if (!IsRemoteControlEnabled)
            return; // fire-and-forget sends would each be refused by the laptop
        var speed = Math.Sqrt(dx * dx + dy * dy);
        var gain = Sensitivity * (1 + Math.Min(speed, 20) / 20);
        _carryX += dx * gain;
        _carryY += dy * gain;
        var ix = (int)_carryX;
        var iy = (int)_carryY;
        _carryX -= ix;
        _carryY -= iy;
        _pendingDx += ix;
        _pendingDy += iy;
        if (!_flushing && (_pendingDx != 0 || _pendingDy != 0))
            _ = FlushMovesAsync();
    }

    /// <summary>Drag along the scroll strip. Natural scrolling: content follows the finger, as on the phone.</summary>
    public void Scroll(double dy)
    {
        if (!IsRemoteControlEnabled)
            return;
        _scrollCarry += dy * ScrollPerDp;
        var wheel = (int)_scrollCarry;
        _scrollCarry -= wheel;
        if (wheel != 0)
            _ = TryAsync(() => _client.ScrollAsync(0, wheel));
    }

    // Gesture events and their continuations run on the UI thread, so these fields need no lock.
    // While one move is on the wire, later ones add up and go as one, so the cursor never falls behind.
    private async Task FlushMovesAsync()
    {
        _flushing = true;
        try
        {
            while (_pendingDx != 0 || _pendingDy != 0)
            {
                var (dx, dy) = (_pendingDx, _pendingDy);
                _pendingDx = _pendingDy = 0;
                await _client.MovePointerAsync(dx, dy);
            }
        }
        catch (Exception ex)
        {
            _pendingDx = _pendingDy = 0;
            Status = CompanionClient.Describe(ex);
        }
        finally
        {
            _flushing = false;
        }
    }

    /// <summary>Lets go of a held button when the user leaves, so the laptop isn't left dragging.</summary>
    public void ReleaseDrag()
    {
        if (!_isDragging)
            return;
        _isDragging = false;
        OnPropertyChanged(nameof(DragText));
        _ = TryAsync(() => _client.MouseButtonAsync(MouseButtonKind.Left, MouseButtonAction.Up));
    }

    private async Task ToggleDragAsync()
    {
        var down = !_isDragging;
        await TryAsync(async () =>
        {
            await _client.MouseButtonAsync(MouseButtonKind.Left, down ? MouseButtonAction.Down : MouseButtonAction.Up);
            _isDragging = down;
            OnPropertyChanged(nameof(DragText));
        });
    }

    private async Task SendTextAsync()
    {
        var text = TypedText;
        if (string.IsNullOrEmpty(text))
            return;
        await TryAsync(async () =>
        {
            await _client.TypeTextAsync(text);
            TypedText = string.Empty;
        });
    }

    private async Task PushClipboardAsync()
    {
        var text = await Clipboard.Default.GetTextAsync();
        if (string.IsNullOrEmpty(text))
        {
            Status = "The phone's clipboard has no text.";
            return;
        }
        await _client.SetClipboardAsync(text);
        Status = "Sent to the laptop's clipboard.";
    }

    private async Task PullClipboardAsync()
    {
        var text = await _client.GetClipboardAsync();
        if (string.IsNullOrEmpty(text))
        {
            Status = "The laptop's clipboard has no text.";
            return;
        }
        await Clipboard.Default.SetTextAsync(text);
        Status = "Copied the laptop's clipboard to this phone.";
    }
}
