using PersonalDeck.Contracts.Profiles;
using PersonalDeck.Contracts.Hubs;
using PersonalDeck.Contracts.Messages;

namespace PersonalDeck.Mobile.Services.Connectivity;

/// <summary>
/// Typed calls to the active laptop's companion features. Failures surface as exceptions whose message is meant
/// for the user: the laptop's HubException text, or the session's "needs Wi-Fi" notice.
/// </summary>
public sealed class CompanionClient(MultiHostSignalRManager connections)
{
    private HostConnectionSession Session
        => connections.ActiveSession ?? throw new InvalidOperationException("Pair a laptop first.");

    public Task<SystemStatsDto> GetSystemStatsAsync(CancellationToken ct = default)
        => Session.InvokeHubAsync<SystemStatsDto>(nameof(IPersonalDeckHub.GetSystemStatsAsync), [], ct);

    public Task<MediaStateDto> GetMediaStateAsync(CancellationToken ct = default)
        => Session.InvokeHubAsync<MediaStateDto>(nameof(IPersonalDeckHub.GetMediaStateAsync), [], ct);

    public Task SendMediaCommandAsync(MediaCommand command)
        => Session.InvokeHubAsync(nameof(IPersonalDeckHub.SendMediaCommandAsync), [command]);

    public Task SetVolumeAsync(int percent) => Session.InvokeHubAsync(nameof(IPersonalDeckHub.SetVolumeAsync), [percent]);
    public Task SetMutedAsync(bool muted) => Session.InvokeHubAsync(nameof(IPersonalDeckHub.SetMutedAsync), [muted]);
    public Task SetMicMutedAsync(bool muted) => Session.InvokeHubAsync(nameof(IPersonalDeckHub.SetMicMutedAsync), [muted]);

    public Task<bool> IsRemoteControlEnabledAsync(CancellationToken ct = default)
        => Session.InvokeHubAsync<bool>(nameof(IPersonalDeckHub.IsRemoteControlEnabledAsync), [], ct);

    public Task MovePointerAsync(int dx, int dy) => Session.SendHubAsync(nameof(IPersonalDeckHub.MovePointerAsync), [dx, dy]);
    public Task ScrollAsync(int dx, int dy) => Session.SendHubAsync(nameof(IPersonalDeckHub.ScrollAsync), [dx, dy]);

    public Task MouseButtonAsync(MouseButtonKind button, MouseButtonAction action)
        => Session.InvokeHubAsync(nameof(IPersonalDeckHub.MouseButtonAsync), [button, action]);

    public Task TypeTextAsync(string text) => Session.InvokeHubAsync(nameof(IPersonalDeckHub.TypeTextAsync), [text]);
    public Task SendKeysAsync(string shortcut) => Session.InvokeHubAsync(nameof(IPersonalDeckHub.SendKeysAsync), [shortcut]);
    public Task SetClipboardAsync(string text) => Session.InvokeHubAsync(nameof(IPersonalDeckHub.SetClipboardAsync), [text]);
    public Task<string?> GetClipboardAsync() => Session.InvokeHubAsync<string?>(nameof(IPersonalDeckHub.GetClipboardAsync), []);
    public Task PowerAsync(PowerAction action) => Session.InvokeHubAsync(nameof(IPersonalDeckHub.PowerAsync), [action]);

    public Task SaveButtonAsync(string profileId, string? folderId, ButtonDto button)
        => Session.InvokeHubAsync(nameof(IPersonalDeckHub.SaveButtonAsync), [profileId, folderId, button]);

    public Task DeleteButtonAsync(string profileId, string? folderId, string buttonId)
        => Session.InvokeHubAsync(nameof(IPersonalDeckHub.DeleteButtonAsync), [profileId, folderId, buttonId]);

    public Task<string> SaveWebsitesAsync(string? actionId, string name, string urls)
        => Session.InvokeHubAsync<string>(nameof(IPersonalDeckHub.SaveWebsitesAsync), [actionId, name, urls]);

    public Task<string> GetWebsitesAsync(string actionId)
        => Session.InvokeHubAsync<string>(nameof(IPersonalDeckHub.GetWebsitesAsync), [actionId]);

    /// <summary>Strips SignalR's "An unexpected error occurred invoking 'X' on the server. HubException: " prefix.</summary>
    public static string Describe(Exception ex)
    {
        var message = ex.Message;
        var marker = message.IndexOf("HubException: ", StringComparison.Ordinal);
        return marker >= 0 ? message[(marker + "HubException: ".Length)..] : message;
    }
}
