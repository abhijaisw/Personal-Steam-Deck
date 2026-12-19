using PersonalDeck.Core.Entities;

namespace PersonalDeck.Mobile.ViewModels;

/// <summary>Chooses what the deck shows after the profile list is reloaded (no MAUI types, so it is unit-tested).</summary>
public static class ProfileSelection
{
    /// <summary>
    /// Re-picks the previous profile by id, since a sync replaces the instance, and re-opens the folders that
    /// were open (outermost first) from the new copy, stopping at the first one that no longer exists.
    /// </summary>
    public static (DeckProfile? Profile, IReadOnlyList<DeckFolder> OpenFolders) Repick(
        IReadOnlyList<DeckProfile> profiles, string? previousProfileId, IReadOnlyList<string> openFolderIds)
    {
        var match = profiles.FirstOrDefault(p => p.ProfileId == previousProfileId);
        if (match is null)
            return (profiles.FirstOrDefault(), []);

        var folders = new List<DeckFolder>();
        foreach (var id in openFolderIds)
        {
            if (match.Folders.FirstOrDefault(f => f.FolderId == id) is not { } folder)
                break;
            folders.Add(folder);
        }
        return (match, folders);
    }
}
