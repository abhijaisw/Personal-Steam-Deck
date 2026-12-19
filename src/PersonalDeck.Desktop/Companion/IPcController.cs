using PersonalDeck.Contracts.Messages;

namespace PersonalDeck.Desktop.Companion;

/// <summary>Everything the phone's companion pages do to this PC. Behind an interface so tests never move the real mouse.</summary>
public interface IPcController
{
    SystemStatsDto GetSystemStats();
    Task<MediaStateDto> GetMediaStateAsync();
    void SendMediaCommand(MediaCommand command);
    void SetVolume(int percent);
    void SetMuted(bool muted);
    void SetMicMuted(bool muted);

    void MovePointer(int dx, int dy);
    void MouseButton(MouseButtonKind button, MouseButtonAction action);
    void Scroll(int dx, int dy);
    void TypeText(string text);
    void SendKeys(IReadOnlyList<ushort> modifiers, ushort key);
    void SetClipboard(string text);
    string? GetClipboard();
    void Power(PowerAction action);
}
