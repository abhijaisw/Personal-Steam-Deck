using System.Runtime.Versioning;
using Microsoft.Win32;

namespace PersonalDeck.Desktop.Host;

[SupportedOSPlatform("windows")]
public static class WindowsStartupManager
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppValueName = "PersonalDeck.Desktop";

    public static void SetStartupEnabled(bool enabled, string? executablePath = null)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
        if (key is null)
            return;

        if (enabled)
        {
            var exe = executablePath ?? Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exe))
                key.SetValue(AppValueName, $"\"{exe}\"");
        }
        else
        {
            key.DeleteValue(AppValueName, throwOnMissingValue: false);
        }
    }

    public static bool IsStartupEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
        return key?.GetValue(AppValueName) is string value && !string.IsNullOrWhiteSpace(value);
    }
}
