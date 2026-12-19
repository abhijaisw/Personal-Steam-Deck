using System.Diagnostics;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.Interfaces;

namespace PersonalDeck.Desktop.Executors;

public sealed class AppLaunchExecutor : IActionExecutor
{
    public bool CanExecute(ActionKind kind) => kind == ActionKind.LaunchApp;

    public Task<ActionExecutionResult> ExecuteAsync(
        AllowlistEntry allowlistEntry,
        DeckAction? action,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var sw = Stopwatch.StartNew();

        var validationError = ValidatePath(allowlistEntry.ExecutableOrCommand, allowlistEntry.AllowedWorkingDirectory);
        if (validationError is not null)
        {
            return Task.FromResult(new ActionExecutionResult(
                ExecutionStatus.Failed,
                sw.Elapsed.TotalMilliseconds,
                validationError));
        }

        if (!File.Exists(allowlistEntry.ExecutableOrCommand))
        {
            return Task.FromResult(new ActionExecutionResult(
                ExecutionStatus.Failed,
                sw.Elapsed.TotalMilliseconds,
                $"Approved executable not found: '{allowlistEntry.ExecutableOrCommand}'."));
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = allowlistEntry.ExecutableOrCommand,
                UseShellExecute = false,
                CreateNoWindow = false
            };

            if (!string.IsNullOrWhiteSpace(allowlistEntry.AllowedWorkingDirectory))
                psi.WorkingDirectory = allowlistEntry.AllowedWorkingDirectory;

            using var process = Process.Start(psi);
            sw.Stop();

            return Task.FromResult(new ActionExecutionResult(
                process is not null ? ExecutionStatus.Succeeded : ExecutionStatus.Failed,
                sw.Elapsed.TotalMilliseconds,
                process is not null ? "Application launched." : "Failed to start application."));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            sw.Stop();
            return Task.FromResult(new ActionExecutionResult(
                ExecutionStatus.Failed,
                sw.Elapsed.TotalMilliseconds,
                $"Launch error: {ex.Message}"));
        }
    }

    public static string? ValidatePath(string? executablePath, string? workingDirectory)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
            return "Executable path is required.";

        if (ContainsPathTraversal(executablePath))
            return "Path traversal ('..') is forbidden in executable path.";

        if (!Path.IsPathFullyQualified(executablePath))
            return "Approved executable path must be fully qualified.";

        if (!string.IsNullOrWhiteSpace(workingDirectory))
        {
            if (ContainsPathTraversal(workingDirectory))
                return "Path traversal ('..') is forbidden in working directory.";

            if (!Path.IsPathFullyQualified(workingDirectory) || !Directory.Exists(workingDirectory))
                return "Approved working directory is invalid or does not exist.";
        }

        return null;
    }

    internal static bool ContainsPathTraversal(string path)
        => path.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries)
               .Any(segment => segment == "..");
}
