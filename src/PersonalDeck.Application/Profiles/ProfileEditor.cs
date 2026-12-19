using System.Text.RegularExpressions;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.ValueObjects;

namespace PersonalDeck.Application.Profiles;

/// <summary>Changes to a profile's buttons, validated the same way wherever the edit comes from.</summary>
public static partial class ProfileEditor
{
    public const int MaxLabelLength = 40;

    /// <summary>Stamps a changed profile with a new version, time and content hash so phones pick it up on sync.</summary>
    public static DeckProfile Stamp(DeckProfile profile, DateTimeOffset now)
    {
        var hash = ConfigPortabilityService.ComputeBundleETag([ProfileMapper.ToDto(profile)], []);
        return profile with { Version = profile.Version + 1, UpdatedUtc = now, ContentHash = hash };
    }

    /// <summary>Adds the button, or replaces the one with the same id, at the root or inside a folder.</summary>
    /// <exception cref="ArgumentException">The button or folder is not valid for this profile.</exception>
    public static DeckProfile UpsertButton(DeckProfile profile, string? folderId, DeckButton button, ISet<string> knownActionIds)
    {
        Validate(profile, button, knownActionIds);
        return Replace(profile, folderId, buttons =>
        {
            if (buttons.Any(b => b.ButtonId != button.ButtonId && b.Row == button.Row && b.Column == button.Column))
                throw new ArgumentException("Another button already uses that spot.");
            return [.. buttons.Where(b => b.ButtonId != button.ButtonId), button];
        });
    }

    public static DeckProfile RemoveButton(DeckProfile profile, string? folderId, string buttonId) =>
        Replace(profile, folderId, buttons => [.. buttons.Where(b => b.ButtonId != buttonId)]);

    private static DeckProfile Replace(DeckProfile profile, string? folderId, Func<IReadOnlyList<DeckButton>, IReadOnlyList<DeckButton>> change)
    {
        if (folderId is null)
            return profile with { RootButtons = change(profile.RootButtons) };

        var folder = profile.Folders.FirstOrDefault(f => f.FolderId == folderId)
            ?? throw new ArgumentException("That folder does not exist.");
        return profile with
        {
            Folders = [.. profile.Folders.Select(f => f.FolderId == folderId ? f with { Buttons = change(f.Buttons) } : f)]
        };
    }

    private static void Validate(DeckProfile profile, DeckButton button, ISet<string> knownActionIds)
    {
        if (string.IsNullOrWhiteSpace(button.ButtonId) || button.ButtonId.Length > 64)
            throw new ArgumentException("The button needs an id.");
        if (string.IsNullOrWhiteSpace(button.Label) || button.Label.Length > MaxLabelLength)
            throw new ArgumentException($"The label must be 1 to {MaxLabelLength} characters.");
        if (button.Row < 0 || button.Row >= profile.Grid.Rows || button.Column < 0 || button.Column >= profile.Grid.Columns)
            throw new ArgumentException("The button is outside the grid.");
        if (button.RowSpan < 1 || button.ColumnSpan < 1 || button.Row + button.RowSpan > profile.Grid.Rows || button.Column + button.ColumnSpan > profile.Grid.Columns)
            throw new ArgumentException("The button does not fit in the grid.");
        if (button.ActionId is not null && !knownActionIds.Contains(button.ActionId))
            throw new ArgumentException("That action does not exist on this laptop.");
        if (button.TargetFolderId is not null && profile.Folders.All(f => f.FolderId != button.TargetFolderId))
            throw new ArgumentException("That folder does not exist.");
        if (!HexColor().IsMatch(button.Style.BackgroundHex) || !HexColor().IsMatch(button.Style.ForegroundHex))
            throw new ArgumentException("Colours must look like #RRGGBB.");
        if (button.Style.IconName is not null && DeckIcons.Find(button.Style.IconName) is null)
            throw new ArgumentException("Unknown icon.");
        if (button.Style.IconBase64 is not null)
            throw new ArgumentException("Custom icon images are not supported.");
    }

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex HexColor();
}
