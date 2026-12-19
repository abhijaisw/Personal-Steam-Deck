using PersonalDeck.Core.Enums;
using PersonalDeck.Core.ValueObjects;

namespace PersonalDeck.Core.Entities;

public sealed record MacroStep(string ActionId, int DelayAfterMs = 50);

public sealed record DeckAction(
    string ActionId,
    string DisplayName,
    ActionKind Kind,
    string AllowlistTemplateId,
    IReadOnlyDictionary<string, string>? Parameters = null,
    string? ScriptSha256 = null,
    int CooldownMs = 120,
    IReadOnlyList<MacroStep>? MacroSteps = null);

public sealed record DeckButton(
    string ButtonId,
    int Row,
    int Column,
    string Label,
    ButtonStyle Style,
    string? ActionId = null,
    string? TargetFolderId = null,
    string? TargetProfileId = null,
    int RowSpan = 1,
    int ColumnSpan = 1);

public sealed record DeckFolder(
    string FolderId,
    string Name,
    string? IconName,
    string? ParentFolderId,
    IReadOnlyList<DeckButton> Buttons);

public sealed record DeckProfile(
    string ProfileId,
    string Name,
    string? Description,
    GridLayout Grid,
    IReadOnlyList<DeckButton> RootButtons,
    IReadOnlyList<DeckFolder> Folders,
    int SortOrder,
    long Version,
    DateTimeOffset UpdatedUtc,
    string ContentHash);

public sealed record AllowlistEntry(
    string ActionId,
    string DisplayName,
    ActionKind Kind,
    string ExecutableOrCommand,
    string? AllowedWorkingDirectory = null,
    string? ExpectedSha256 = null,
    int MaxMacroDelayMs = 5000,
    bool IsEnabled = true);

public sealed record LaptopHost(
    string HostId,
    string HostName,
    int Port,
    string CertFingerprintSha256,
    IReadOnlyList<TransportEndpoint> Endpoints,
    TransportKind PreferredTransport = TransportKind.LanWifi,
    long ConfigVersion = 0,
    string? ConfigETag = null,
    DateTimeOffset? LastConnectedUtc = null);

public sealed record PairedDevice(
    string DeviceId,
    string DeviceName,
    string PublicKeyBase64,
    string TokenHashSha256,
    DateTimeOffset PairedUtc,
    DateTimeOffset? LastSeenUtc = null,
    bool IsRevoked = false);

public sealed record PairingSession(
    string SessionId,
    string Nonce,
    string SasCode,
    DateTimeOffset CreatedUtc,
    DateTimeOffset ExpiresUtc,
    bool IsUsed = false);
