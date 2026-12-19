using Microsoft.Extensions.Options;
using PersonalDeck.Desktop.Configuration;

namespace PersonalDeck.Desktop.Companion;

/// <summary>
/// The laptop-side switch for trackpad, keyboard, clipboard and power. Off by default; a marker file in the
/// data directory keeps the choice across server restarts.
/// </summary>
public sealed class RemoteControlGate
{
    private readonly string _markerPath;
    private volatile bool _enabled;

    public RemoteControlGate(IOptions<DesktopAgentOptions> options)
    {
        _markerPath = Path.Combine(options.Value.DataDirectory, "remote-control.enabled");
        _enabled = File.Exists(_markerPath);
    }

    public bool IsEnabled
    {
        get => _enabled;
        set
        {
            if (value)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_markerPath)!);
                File.WriteAllText(_markerPath, string.Empty);
            }
            else
            {
                File.Delete(_markerPath);
            }

            _enabled = value;
        }
    }
}
