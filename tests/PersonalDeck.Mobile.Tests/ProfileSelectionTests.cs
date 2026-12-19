using PersonalDeck.Core.Entities;
using PersonalDeck.Core.ValueObjects;
using PersonalDeck.Mobile.ViewModels;

namespace PersonalDeck.Mobile.Tests;

public sealed class ProfileSelectionTests
{
    private static DeckProfile Profile(string id, long version, params DeckFolder[] folders)
        => new(id, id, null, new GridLayout(3, 4), [], folders, 0, version, DateTimeOffset.UnixEpoch, "");

    private static DeckFolder Folder(string id) => new(id, id, null, null, []);

    [Fact]
    public void SyncedCopyOfTheSameProfile_IsPickedAndOpenFolderIsKept()
    {
        var synced = Profile("work", 2, Folder("git"));

        var (profile, folders) = ProfileSelection.Repick([Profile("home", 1), synced], "work", ["git"]);

        Assert.Same(synced, profile);
        Assert.Equal("git", Assert.Single(folders).FolderId);
        Assert.Same(synced.Folders[0], folders[0]); // the new folder content, not the old one
    }

    [Fact]
    public void FolderThatNoLongerExists_IsDropped()
    {
        var (_, folders) = ProfileSelection.Repick([Profile("work", 2)], "work", ["git"]);
        Assert.Empty(folders);
    }

    [Fact]
    public void UnknownPreviousProfile_FallsBackToFirstWithoutFolders()
    {
        var (profile, folders) = ProfileSelection.Repick([Profile("home", 1, Folder("git"))], "gone", ["git"]);

        Assert.Equal("home", profile!.ProfileId);
        Assert.Empty(folders);
    }

    [Fact]
    public void NoProfiles_GivesNothing()
    {
        var (profile, folders) = ProfileSelection.Repick([], "work", []);
        Assert.Null(profile);
        Assert.Empty(folders);
    }
}
