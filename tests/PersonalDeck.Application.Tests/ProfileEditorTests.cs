using PersonalDeck.Application.Profiles;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.ValueObjects;

namespace PersonalDeck.Application.Tests;

public sealed class ProfileEditorTests
{
    private static readonly HashSet<string> Actions = ["mute", "camera"];

    private static DeckProfile Profile() => new(
        "p", "Teams", null, new GridLayout(2, 3),
        [new DeckButton("b1", 0, 0, "Mute", new ButtonStyle(), "mute")],
        [new DeckFolder("f1", "More", null, null, [])],
        0, 7, DateTimeOffset.UnixEpoch, string.Empty);

    private static DeckButton Button(string id, int row, int col, string? action = "camera", string? icon = null) =>
        new(id, row, col, "Camera", new ButtonStyle("#123456", "#FFFFFF", icon), action);

    [Fact]
    public void UpsertButton_NewButtonOnAFreeSpot_IsAdded()
    {
        var edited = ProfileEditor.UpsertButton(Profile(), null, Button("b2", 0, 1, icon: "video"), Actions);

        Assert.Equal(["b1", "b2"], edited.RootButtons.Select(b => b.ButtonId));
    }

    [Fact]
    public void UpsertButton_SameId_ReplacesInsteadOfDuplicating()
    {
        var edited = ProfileEditor.UpsertButton(Profile(), null, Button("b1", 1, 2), Actions);

        var only = Assert.Single(edited.RootButtons);
        Assert.Equal((1, 2, "camera"), (only.Row, only.Column, only.ActionId));
    }

    [Fact]
    public void UpsertButton_IntoFolder_LeavesRootAlone()
    {
        var edited = ProfileEditor.UpsertButton(Profile(), "f1", Button("b2", 0, 0), Actions);

        Assert.Single(edited.RootButtons);
        Assert.Equal("b2", Assert.Single(edited.Folders[0].Buttons).ButtonId);
    }

    [Theory]
    [InlineData("b2", 0, 0, "camera", null)]        // spot taken by b1
    [InlineData("b2", 2, 0, "camera", null)]        // row outside a 2-row grid
    [InlineData("b2", 0, 1, "format-disk", null)]   // action the laptop does not have
    [InlineData("b2", 0, 1, "camera", "no-such")]   // unknown icon
    public void UpsertButton_InvalidButton_IsRejected(string id, int row, int col, string action, string? icon)
    {
        Assert.Throws<ArgumentException>(() =>
            ProfileEditor.UpsertButton(Profile(), null, Button(id, row, col, action, icon), Actions));
    }

    [Fact]
    public void UpsertButton_BadColourOrLongLabel_IsRejected()
    {
        var badColour = Button("b2", 0, 1) with { Style = new ButtonStyle("red") };
        var longLabel = Button("b2", 0, 1) with { Label = new string('x', ProfileEditor.MaxLabelLength + 1) };

        Assert.Throws<ArgumentException>(() => ProfileEditor.UpsertButton(Profile(), null, badColour, Actions));
        Assert.Throws<ArgumentException>(() => ProfileEditor.UpsertButton(Profile(), null, longLabel, Actions));
    }

    [Fact]
    public void RemoveButton_RemovesOnlyThatButton()
    {
        var withTwo = ProfileEditor.UpsertButton(Profile(), null, Button("b2", 0, 1), Actions);

        var edited = ProfileEditor.RemoveButton(withTwo, null, "b1");

        Assert.Equal("b2", Assert.Single(edited.RootButtons).ButtonId);
    }

    [Fact]
    public void Stamp_BumpsVersionTimeAndHash()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(1);

        var stamped = ProfileEditor.Stamp(Profile(), now);

        Assert.Equal((8L, now), (stamped.Version, stamped.UpdatedUtc));
        Assert.NotEmpty(stamped.ContentHash);
    }

    [Fact]
    public void DeckIcons_EveryIconHasPathData()
    {
        Assert.All(DeckIcons.All, icon => Assert.StartsWith("M", icon.Value));
        Assert.Null(DeckIcons.Find("no-such"));
    }

    [Fact]
    public void StarterButtons_AllUseKnownIcons()
    {
        var buttons = DefaultProfileSeeder.BuildDefaultProfiles(DateTimeOffset.UnixEpoch).SelectMany(p => p.RootButtons);

        Assert.All(buttons, b => Assert.NotNull(DeckIcons.Find(b.Style.IconName)));
    }
}
