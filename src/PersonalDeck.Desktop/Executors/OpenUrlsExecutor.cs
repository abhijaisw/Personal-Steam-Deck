using System.ComponentModel;
using System.Diagnostics;
using PersonalDeck.Application.Actions;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.Interfaces;

namespace PersonalDeck.Desktop.Executors;

/// <summary>Opens the action's URLs as tabs in a new Chrome window, or in the default browser if Chrome is missing.</summary>
public sealed class OpenUrlsExecutor : IActionExecutor
{
    public bool CanExecute(ActionKind kind) => kind == ActionKind.OpenUrls;

    public Task<ActionExecutionResult> ExecuteAsync(AllowlistEntry allowlistEntry, DeckAction? action, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var sw = Stopwatch.StartNew();
        if (!UrlList.TryParse(allowlistEntry.ExecutableOrCommand, out var urls, out var error))
            return Task.FromResult(new ActionExecutionResult(ExecutionStatus.Failed, sw.Elapsed.TotalMilliseconds, error));

        try
        {
            try
            {
                // "chrome" resolves through Windows' App Paths, so no install folder is hard-coded.
                using var _ = Process.Start(new ProcessStartInfo("chrome", "--new-window " + string.Join(' ', urls.Select(u => $"\"{u}\"")))
                {
                    UseShellExecute = true
                });
            }
            catch (Win32Exception)
            {
                foreach (var url in urls)
                    using (Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })) { }
            }

            return Task.FromResult(new ActionExecutionResult(ExecutionStatus.Succeeded, sw.Elapsed.TotalMilliseconds, $"Opened {urls.Count} URL(s)."));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Task.FromResult(new ActionExecutionResult(ExecutionStatus.Failed, sw.Elapsed.TotalMilliseconds, $"Could not open the URLs: {ex.Message}"));
        }
    }
}
