using PersonalDeck.Contracts.Profiles;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.ValueObjects;

namespace PersonalDeck.Application.Profiles;

public static class ProfileMapper
{
    public static ProfileDto ToDto(DeckProfile profile) => new(
        profile.ProfileId,
        profile.Name,
        profile.Description,
        profile.Grid.Rows,
        profile.Grid.Columns,
        profile.RootButtons.Select(ToDto).ToArray(),
        profile.Folders.Select(ToDto).ToArray(),
        profile.SortOrder,
        profile.Version,
        profile.UpdatedUtc.UtcTicks,
        profile.ContentHash);

    public static DeckProfile ToEntity(ProfileDto dto) => new(
        dto.ProfileId,
        dto.Name,
        dto.Description,
        new GridLayout(dto.Rows, dto.Columns),
        dto.RootButtons.Select(ToEntity).ToArray(),
        dto.Folders.Select(ToEntity).ToArray(),
        dto.SortOrder,
        dto.Version,
        new DateTimeOffset(dto.UpdatedUtcTicks, TimeSpan.Zero),
        dto.ContentHash);

    public static FolderDto ToDto(DeckFolder folder) => new(
        folder.FolderId,
        folder.Name,
        folder.IconName,
        folder.ParentFolderId,
        folder.Buttons.Select(ToDto).ToArray());

    public static DeckFolder ToEntity(FolderDto dto) => new(
        dto.FolderId,
        dto.Name,
        dto.IconName,
        dto.ParentFolderId,
        dto.Buttons.Select(ToEntity).ToArray());

    public static ButtonDto ToDto(DeckButton button) => new(
        button.ButtonId,
        button.Row,
        button.Column,
        button.Label,
        new ButtonStyleDto(
            button.Style.BackgroundHex,
            button.Style.ForegroundHex,
            button.Style.IconName,
            button.Style.IconBase64,
            button.Style.FontSize),
        button.ActionId,
        button.TargetFolderId,
        button.TargetProfileId,
        button.RowSpan,
        button.ColumnSpan);

    public static DeckButton ToEntity(ButtonDto dto) => new(
        dto.ButtonId,
        dto.Row,
        dto.Column,
        dto.Label,
        new ButtonStyle(
            dto.Style.BackgroundHex,
            dto.Style.ForegroundHex,
            dto.Style.IconName,
            dto.Style.IconBase64,
            dto.Style.FontSize),
        dto.ActionId,
        dto.TargetFolderId,
        dto.TargetProfileId,
        dto.RowSpan,
        dto.ColumnSpan);

    public static ActionDto ToDto(DeckAction action) => new(
        action.ActionId,
        action.DisplayName,
        (int)action.Kind,
        action.AllowlistTemplateId,
        action.Parameters,
        action.ScriptSha256,
        action.CooldownMs,
        action.MacroSteps?.Select(s => new MacroStepDto(s.ActionId, s.DelayAfterMs)).ToArray());

    public static DeckAction ToEntity(ActionDto dto) => new(
        dto.ActionId,
        dto.DisplayName,
        (ActionKind)dto.Kind,
        dto.AllowlistTemplateId,
        dto.Parameters,
        dto.ScriptSha256,
        dto.CooldownMs,
        dto.MacroSteps?.Select(s => new MacroStep(s.ActionId, s.DelayAfterMs)).ToArray());
}
