using System.Diagnostics;
using System.Runtime.Versioning;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.Interfaces;

namespace PersonalDeck.Desktop.Executors;

[SupportedOSPlatform("windows")]
public sealed class SystemControlExecutor : IActionExecutor
{
    public bool CanExecute(ActionKind kind) => kind == ActionKind.SystemControl;

    public Task<ActionExecutionResult> ExecuteAsync(
        AllowlistEntry allowlistEntry,
        DeckAction? action,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var sw = Stopwatch.StartNew();

        if (!Enum.TryParse<SystemControlKind>(allowlistEntry.ExecutableOrCommand, ignoreCase: true, out var control))
        {
            return Task.FromResult(new ActionExecutionResult(
                ExecutionStatus.Failed,
                sw.Elapsed.TotalMilliseconds,
                $"Unknown system control '{allowlistEntry.ExecutableOrCommand}'."));
        }

        bool ok = control switch
        {
            SystemControlKind.VolumeUp => Win32NativeMethods.SendKeyChord([], Win32NativeMethods.VkVolumeUp),
            SystemControlKind.VolumeDown => Win32NativeMethods.SendKeyChord([], Win32NativeMethods.VkVolumeDown),
            SystemControlKind.VolumeMute => Win32NativeMethods.SendKeyChord([], Win32NativeMethods.VkVolumeMute),
            SystemControlKind.MediaPlayPause => Win32NativeMethods.SendKeyChord([], Win32NativeMethods.VkMediaPlayPause),
            SystemControlKind.MediaNext => Win32NativeMethods.SendKeyChord([], Win32NativeMethods.VkMediaNextTrack),
            SystemControlKind.MediaPrevious => Win32NativeMethods.SendKeyChord([], Win32NativeMethods.VkMediaPrevTrack),
            SystemControlKind.ScreenshotRegion => Win32NativeMethods.SendKeyChord(
                [Win32NativeMethods.VkLWin, Win32NativeMethods.VkShift], 'S'),
            SystemControlKind.LockScreen => Win32NativeMethods.LockWorkStation(),
            _ => false
        };

        sw.Stop();
        return Task.FromResult(new ActionExecutionResult(
            ok ? ExecutionStatus.Succeeded : ExecutionStatus.Failed,
            sw.Elapsed.TotalMilliseconds,
            ok ? $"System control '{control}' executed." : $"System control '{control}' failed."));
    }
}
