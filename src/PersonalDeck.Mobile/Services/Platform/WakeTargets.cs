using PersonalDeck.Contracts.Hubs;
using PersonalDeck.Mobile.Services.Connectivity;

namespace PersonalDeck.Mobile.Services.Platform;

/// <summary>Remembers each laptop's network card addresses while it is online, so the phone can wake it when it is not.</summary>
public static class WakeTargets
{
    private static string Key(string hostId) => $"wake:{hostId}";

    public static async Task RememberAsync(HostConnectionSession session)
    {
        try
        {
            var macs = await session.InvokeHubAsync<string[]>(nameof(IPersonalDeckHub.GetWakeAddressesAsync), []).ConfigureAwait(false);
            if (macs.Length > 0)
                Preferences.Default.Set(Key(session.Host.HostId), string.Join(',', macs));
        }
        catch (Exception)
        {
            // Older laptop versions don't offer this, and Bluetooth-only sessions can't ask; waking just stays unavailable.
        }
    }

    public static IReadOnlyList<string> Get(string hostId) =>
        Preferences.Default.Get(Key(hostId), string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries);
}
