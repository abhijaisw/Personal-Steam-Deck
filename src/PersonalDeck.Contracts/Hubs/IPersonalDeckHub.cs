using PersonalDeck.Contracts.Messages;
using PersonalDeck.Contracts.Profiles;

namespace PersonalDeck.Contracts.Hubs;

public static class DeckProtocolConstants
{
    public const int ProtocolVersion = 1;
    public const string HubRoute = "/hubs/deck";
    public const int DefaultPort = 5190;
}

public interface IPersonalDeckHub
{
    ValueTask<ExecuteButtonAck> ExecuteButtonAsync(ExecuteButtonRequest request);
    ValueTask<HostStatusSnapshot> GetHostStatusAsync();
    ValueTask<SyncProfilesResponse> SyncProfilesAsync(SyncProfilesRequest request);
    ValueTask PingAsync(long clientSentUtcTicks);

    // Monitor and media: allowed for any paired phone.
    ValueTask<SystemStatsDto> GetSystemStatsAsync();
    ValueTask<MediaStateDto> GetMediaStateAsync();
    ValueTask SendMediaCommandAsync(MediaCommand command);
    ValueTask SetVolumeAsync(int percent);
    ValueTask SetMutedAsync(bool muted);
    ValueTask SetMicMutedAsync(bool muted);

    // Remote control: only while enabled on the laptop.
    ValueTask<bool> IsRemoteControlEnabledAsync();
    ValueTask MovePointerAsync(int dx, int dy);
    ValueTask MouseButtonAsync(MouseButtonKind button, MouseButtonAction action);
    ValueTask ScrollAsync(int dx, int dy);
    ValueTask TypeTextAsync(string text);
    ValueTask SendKeysAsync(string shortcut);
    ValueTask SetClipboardAsync(string text);
    ValueTask<string?> GetClipboardAsync();
    ValueTask PowerAsync(PowerAction action);
}

public interface IPersonalDeckClient
{
    Task OnActionCompleted(ActionResultEvent result);
    Task OnHostStatusChanged(HostStatusSnapshot status);
    Task OnProfilesUpdated(ConfigBundleDto bundle);
    Task OnPong(long clientSentUtcTicks, long serverUtcTicks);
    Task OnDeviceRevoked(string reason);
}
