using System.Diagnostics;
using System.Runtime.Versioning;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.Interfaces;

namespace PersonalDeck.Desktop.Executors;

[SupportedOSPlatform("windows")]
public sealed class Win32SendInputExecutor : IActionExecutor
{
    public bool CanExecute(ActionKind kind) => kind == ActionKind.KeyboardShortcut;

    public Task<ActionExecutionResult> ExecuteAsync(
        AllowlistEntry allowlistEntry,
        DeckAction? action,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var sw = Stopwatch.StartNew();

        if (!KeyboardShortcutParser.TryParse(allowlistEntry.ExecutableOrCommand, out var parsed, out var error) ||
            parsed is null)
        {
            return Task.FromResult(new ActionExecutionResult(
                ExecutionStatus.Failed,
                sw.Elapsed.TotalMilliseconds,
                error ?? "Invalid keyboard shortcut."));
        }

        var ok = Win32NativeMethods.SendKeyChord(parsed.Modifiers, parsed.PrimaryKey);
        sw.Stop();

        return Task.FromResult(new ActionExecutionResult(
            ok ? ExecutionStatus.Succeeded : ExecutionStatus.Failed,
            sw.Elapsed.TotalMilliseconds,
            ok ? "Shortcut sent." : "Win32 SendInput failed."));
    }
}
