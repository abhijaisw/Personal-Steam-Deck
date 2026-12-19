using System.Diagnostics;
using System.Security.Cryptography;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.Interfaces;

namespace PersonalDeck.Desktop.Executors;

public sealed class AllowlistedScriptExecutor : IActionExecutor
{
    private static readonly string[] AllowedExtensions = [".ps1", ".cmd", ".bat"];

    public bool CanExecute(ActionKind kind) => kind == ActionKind.RunAllowlistedScript;

    public async Task<ActionExecutionResult> ExecuteAsync(
        AllowlistEntry allowlistEntry,
        DeckAction? action,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();

        var validationError = ValidateScriptEntry(allowlistEntry);
        if (validationError is not null)
        {
            return new ActionExecutionResult(ExecutionStatus.Failed, sw.Elapsed.TotalMilliseconds, validationError);
        }

        var actualHash = await ComputeFileSha256Async(allowlistEntry.ExecutableOrCommand, ct).ConfigureAwait(false);
        if (!string.Equals(actualHash, allowlistEntry.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            return new ActionExecutionResult(
                ExecutionStatus.RejectedNotAllowlisted,
                sw.Elapsed.TotalMilliseconds,
                "Script SHA-256 integrity verification failed.");
        }

        var ext = Path.GetExtension(allowlistEntry.ExecutableOrCommand);
        var psi = ext.Equals(".ps1", StringComparison.OrdinalIgnoreCase)
            ? CreatePowerShellStartInfo(allowlistEntry)
            : CreateBatchStartInfo(allowlistEntry);

        try
        {
            using var process = Process.Start(psi);
            if (process is null)
                return new ActionExecutionResult(ExecutionStatus.Failed, sw.Elapsed.TotalMilliseconds, "Failed to start script process.");

            try
            {
                await process.WaitForExitAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch { /* best effort */ }
                throw;
            }

            sw.Stop();
            var ok = process.ExitCode == 0;
            return new ActionExecutionResult(
                ok ? ExecutionStatus.Succeeded : ExecutionStatus.Failed,
                sw.Elapsed.TotalMilliseconds,
                ok ? "Script completed." : $"Script exited with code {process.ExitCode}.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new ActionExecutionResult(ExecutionStatus.Failed, sw.Elapsed.TotalMilliseconds, $"Script error: {ex.Message}");
        }
    }

    public static string? ValidateScriptEntry(AllowlistEntry entry)
    {
        var pathError = AppLaunchExecutor.ValidatePath(entry.ExecutableOrCommand, entry.AllowedWorkingDirectory);
        if (pathError is not null)
            return pathError;

        var ext = Path.GetExtension(entry.ExecutableOrCommand);
        if (!AllowedExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase))
            return $"Script extension '{ext}' is not permitted.";

        if (!File.Exists(entry.ExecutableOrCommand))
            return $"Allowlisted script not found: '{entry.ExecutableOrCommand}'.";

        if (string.IsNullOrWhiteSpace(entry.ExpectedSha256))
            return "Allowlisted script requires an ExpectedSha256 integrity hash.";

        return null;
    }

    public static async Task<string> ComputeFileSha256Async(string filePath, CancellationToken ct = default)
    {
        await using var stream = File.OpenRead(filePath);
        var hash = await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static ProcessStartInfo CreatePowerShellStartInfo(AllowlistEntry entry)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            UseShellExecute = false,
            CreateNoWindow = true // output goes to the hidden console; redirecting it without reading it hangs the script once the pipe fills
        };
        psi.ArgumentList.Add("-NoProfile");
        psi.ArgumentList.Add("-NonInteractive");
        psi.ArgumentList.Add("-ExecutionPolicy");
        psi.ArgumentList.Add("Bypass");
        psi.ArgumentList.Add("-File");
        psi.ArgumentList.Add(entry.ExecutableOrCommand);
        if (!string.IsNullOrWhiteSpace(entry.AllowedWorkingDirectory))
            psi.WorkingDirectory = entry.AllowedWorkingDirectory;
        return psi;
    }

    private static ProcessStartInfo CreateBatchStartInfo(AllowlistEntry entry)
    {
        var psi = new ProcessStartInfo
        {
            FileName = entry.ExecutableOrCommand,
            UseShellExecute = false,
            CreateNoWindow = true // output goes to the hidden console; redirecting it without reading it hangs the script once the pipe fills
        };
        if (!string.IsNullOrWhiteSpace(entry.AllowedWorkingDirectory))
            psi.WorkingDirectory = entry.AllowedWorkingDirectory;
        return psi;
    }
}
