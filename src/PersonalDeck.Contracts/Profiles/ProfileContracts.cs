using MessagePack;

namespace PersonalDeck.Contracts.Profiles;

[MessagePackObject]
public sealed record MacroStepDto(
    [property: Key(0)] string ActionId,
    [property: Key(1)] int DelayAfterMs);

[MessagePackObject]
public sealed record ActionDto(
    [property: Key(0)] string ActionId,
    [property: Key(1)] string DisplayName,
    [property: Key(2)] int Kind,
    [property: Key(3)] string AllowlistTemplateId,
    [property: Key(4)] IReadOnlyDictionary<string, string>? Parameters,
    [property: Key(5)] string? ScriptSha256,
    [property: Key(6)] int CooldownMs,
    [property: Key(7)] IReadOnlyList<MacroStepDto>? MacroSteps);

[MessagePackObject]
public sealed record ButtonStyleDto(
    [property: Key(0)] string BackgroundHex,
    [property: Key(1)] string ForegroundHex,
    [property: Key(2)] string? IconName,
    [property: Key(3)] string? IconBase64,
    [property: Key(4)] int FontSize);

[MessagePackObject]
public sealed record ButtonDto(
    [property: Key(0)] string ButtonId,
    [property: Key(1)] int Row,
    [property: Key(2)] int Column,
    [property: Key(3)] string Label,
    [property: Key(4)] ButtonStyleDto Style,
    [property: Key(5)] string? ActionId,
    [property: Key(6)] string? TargetFolderId,
    [property: Key(7)] string? TargetProfileId,
    [property: Key(8)] int RowSpan,
    [property: Key(9)] int ColumnSpan);

[MessagePackObject]
public sealed record FolderDto(
    [property: Key(0)] string FolderId,
    [property: Key(1)] string Name,
    [property: Key(2)] string? IconName,
    [property: Key(3)] string? ParentFolderId,
    [property: Key(4)] IReadOnlyList<ButtonDto> Buttons);

[MessagePackObject]
public sealed record ProfileDto(
    [property: Key(0)] string ProfileId,
    [property: Key(1)] string Name,
    [property: Key(2)] string? Description,
    [property: Key(3)] int Rows,
    [property: Key(4)] int Columns,
    [property: Key(5)] IReadOnlyList<ButtonDto> RootButtons,
    [property: Key(6)] IReadOnlyList<FolderDto> Folders,
    [property: Key(7)] int SortOrder,
    [property: Key(8)] long Version,
    [property: Key(9)] long UpdatedUtcTicks,
    [property: Key(10)] string ContentHash);

[MessagePackObject]
public sealed record ConfigBundleDto(
    [property: Key(0)] int SchemaVersion,
    [property: Key(1)] long ConfigVersion,
    [property: Key(2)] string ETag,
    [property: Key(3)] long ExportedUtcTicks,
    [property: Key(4)] string SourceHostId,
    [property: Key(5)] IReadOnlyList<ProfileDto> Profiles,
    [property: Key(6)] IReadOnlyList<ActionDto> Actions);

[MessagePackObject]
public sealed record SyncProfilesRequest(
    [property: Key(0)] long KnownConfigVersion,
    [property: Key(1)] string? KnownETag);

[MessagePackObject]
public sealed record SyncProfilesResponse(
    [property: Key(0)] bool UpToDate,
    [property: Key(1)] ConfigBundleDto? Bundle);
