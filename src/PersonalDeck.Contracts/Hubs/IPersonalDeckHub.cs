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

    // Editing the deck from the phone: any paired phone. Buttons can only use actions already allowed on the laptop.
    ValueTask SaveButtonAsync(string profileId, string? folderId, ButtonDto button);
    ValueTask DeleteButtonAsync(string profileId, string? folderId, string buttonId);

    // Website lists ("Open URLs" actions) are the one kind of action a phone may create or change.
    // Returns the action id; a null actionId creates a new list.
    ValueTask<string> SaveWebsitesAsync(string? actionId, string name, string urls);
    ValueTask<string> GetWebsitesAsync(string actionId);

    // Wake-on-LAN: the laptop's network card addresses, so the phone can wake it later.
    ValueTask<string[]> GetWakeAddressesAsync();
}

public interface IPersonalDeckClient
{
    Task OnActionCompleted(ActionResultEvent result);
    Task OnHostStatusChanged(HostStatusSnapshot status);
    Task OnProfilesUpdated(ConfigBundleDto bundle);
    Task OnPong(long clientSentUtcTicks, long serverUtcTicks);
    Task OnDeviceRevoked(string reason);
}
