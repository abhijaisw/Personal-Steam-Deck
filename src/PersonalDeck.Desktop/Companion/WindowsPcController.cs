using System.Diagnostics;
using System.Runtime.Versioning;
using PersonalDeck.Contracts.Messages;
using Windows.Media.Control;
using N = PersonalDeck.Desktop.Executors.Win32NativeMethods;

namespace PersonalDeck.Desktop.Companion;

[SupportedOSPlatform("windows10.0.19041.0")]
public sealed class WindowsPcController : IPcController, IDisposable
{
    private readonly SystemStatsSampler _stats = new();
    private readonly SemaphoreSlim _mediaGate = new(1, 1);
    private GlobalSystemMediaTransportControlsSessionManager? _media;

    public void Dispose()
    {
        _stats.Dispose();
        _mediaGate.Dispose();
    }

    public SystemStatsDto GetSystemStats() => _stats.Sample();

    public async Task<MediaStateDto> GetMediaStateAsync()
    {
        var (volume, muted) = CoreAudio.GetSpeaker();
        var micMuted = CoreAudio.GetMicMuted() ?? false;
        string? title = null, artist = null, source = null;
        var playing = false;

        await _mediaGate.WaitAsync().ConfigureAwait(false);
        try
        {
            _media ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            var session = _media.GetCurrentSession();
            if (session is not null)
            {
                var props = await session.TryGetMediaPropertiesAsync();
                title = NullIfEmpty(props?.Title);
                artist = NullIfEmpty(props?.Artist);
                source = NullIfEmpty(session.SourceAppUserModelId);
                playing = session.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            }
        }
        finally
        {
            _mediaGate.Release();
        }

        return new MediaStateDto(title, artist, source, playing, volume, muted, micMuted);
    }

    // Media keys reach whichever player Windows considers current, same as a keyboard's media keys.
    public void SendMediaCommand(MediaCommand command) => Ensure(N.SendKeyChord([], command switch
    {
        MediaCommand.Next => N.VkMediaNextTrack,
        MediaCommand.Previous => N.VkMediaPrevTrack,
        _ => N.VkMediaPlayPause
    }), "media key");

    public void SetVolume(int percent) => CoreAudio.SetSpeakerVolume(percent);
    public void SetMuted(bool muted) => CoreAudio.SetSpeakerMuted(muted);
    public void SetMicMuted(bool muted) => CoreAudio.SetMicMuted(muted);

    public void MovePointer(int dx, int dy) => Ensure(N.SendMouse((N.MouseEventFMove, dx, dy, 0)), "pointer move");

    public void MouseButton(MouseButtonKind button, MouseButtonAction action)
    {
        var (down, up) = button switch
        {
            MouseButtonKind.Right => (N.MouseEventFRightDown, N.MouseEventFRightUp),
            MouseButtonKind.Middle => (N.MouseEventFMiddleDown, N.MouseEventFMiddleUp),
            _ => (N.MouseEventFLeftDown, N.MouseEventFLeftUp)
        };

        var ok = action switch
        {
            MouseButtonAction.Down => N.SendMouse((down, 0, 0, 0)),
            MouseButtonAction.Up => N.SendMouse((up, 0, 0, 0)),
            _ => N.SendMouse((down, 0, 0, 0), (up, 0, 0, 0))
        };
        Ensure(ok, "mouse button");
    }

    public void Scroll(int dx, int dy)
    {
        var events = new List<(uint, int, int, int)>(2);
        if (dy != 0) events.Add((N.MouseEventFWheel, 0, 0, dy));
        if (dx != 0) events.Add((N.MouseEventFHWheel, 0, 0, dx));
        if (events.Count > 0)
            Ensure(N.SendMouse([.. events]), "scroll");
    }

    public void TypeText(string text) => Ensure(N.TypeUnicode(text), "typing");

    public void SendKeys(IReadOnlyList<ushort> modifiers, ushort key) => Ensure(N.SendKeyChord(modifiers, key), "key press");

    // The clipboard needs an STA thread; the retry overload rides out another app briefly holding it open.
    public void SetClipboard(string text) => RunSta(() => { Clipboard.SetDataObject(text, copy: true, retryTimes: 5, retryDelay: 100); return 0; });

    public string? GetClipboard() => RunSta(() => Clipboard.ContainsText() ? Clipboard.GetText() : null);

    public void Power(PowerAction action)
    {
        switch (action)
        {
            case PowerAction.Lock:
                Ensure(N.LockWorkStation(), "lock");
                break;
            case PowerAction.Sleep:
                Ensure(N.SetSuspendState(hibernate: false, forceCritical: false, disableWakeEvent: false), "sleep");
                break;
            case PowerAction.Restart:
            case PowerAction.Shutdown:
                using (Process.Start(new ProcessStartInfo("shutdown.exe", action == PowerAction.Restart ? "/r /t 0" : "/s /t 0")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                })) { }
                break;
        }
    }

    private static T RunSta<T>(Func<T> work)
    {
        T result = default!;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { result = work(); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null)
            throw new InvalidOperationException("Clipboard is not available right now.", error);
        return result;
    }

    private static void Ensure(bool ok, string what)
    {
        if (!ok)
            throw new InvalidOperationException($"Windows refused the {what}. Is a full-screen or admin window focused?");
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
}
