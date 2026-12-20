using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PersonalDeck.Application.Actions;
using PersonalDeck.Application.Pairing;
using PersonalDeck.Application.Profiles;
using PersonalDeck.Application.Telemetry;
using PersonalDeck.Contracts.Pairing;
using PersonalDeck.Contracts.Profiles;
using PersonalDeck.Contracts.Serialization;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.Interfaces;
using PersonalDeck.Infrastructure.Portability;
using QRCoder;

namespace PersonalDeck.Web.Services;

public sealed record DashboardOverview(
    string HostId,
    string HostName,
    int Port,
    bool IsEmbeddedDesktopAgent,
    int ConnectedDeviceCount,
    int PairedDeviceCount,
    int LaptopHostCount,
    int ProfileCount,
    int TotalButtonCount,
    int ActionCount,
    long ConfigVersion,
    string ConfigETag,
    LatencyPercentiles Latency);

public sealed record ActionSaveResult(bool Success, string? ErrorMessage = null);

public sealed record PairingQrDisplay(PairingQrPayload Payload, string PngBase64DataUri);

public sealed class DashboardService
{
    private const int MaxMacroSteps = 20;
    private const int MaxMacroDelayMs = 5000;

    private readonly IProfileRepository _profiles;
    private readonly IActionRepository _actions;
    private readonly IAllowlistRepository _allowlist;
    private readonly IDeviceStore _devices;
    private readonly ConfigPortabilityService _portability;
    private readonly PairingOrchestrator _pairing;
    private readonly LatencyTracker _latency;
    private readonly IDashboardHostContext _hostContext;
    private readonly IClock _clock;

    public DashboardService(
        IProfileRepository profiles,
        IActionRepository actions,
        IAllowlistRepository allowlist,
        IDeviceStore devices,
        ConfigPortabilityService portability,
        PairingOrchestrator pairing,
        LatencyTracker latency,
        IDashboardHostContext hostContext,
        IClock clock)
    {
        _profiles = profiles;
        _actions = actions;
        _allowlist = allowlist;
        _devices = devices;
        _portability = portability;
        _pairing = pairing;
        _latency = latency;
        _hostContext = hostContext;
        _clock = clock;
    }

    public async Task<DashboardOverview> GetOverviewAsync(CancellationToken ct = default)
    {
        var profiles = await _profiles.GetAllAsync(ct).ConfigureAwait(false);
        var actions = await _actions.GetAllAsync(ct).ConfigureAwait(false);
        var devices = await _devices.GetPairedDevicesAsync(ct).ConfigureAwait(false);
        var hosts = await _devices.GetHostsAsync(ct).ConfigureAwait(false);
        var (version, etag) = await _profiles.GetBundleVersionAsync(ct).ConfigureAwait(false);

        var buttonCount = profiles.Sum(p => p.RootButtons.Count + p.Folders.Sum(f => f.Buttons.Count));

        return new DashboardOverview(
            _hostContext.HostId,
            _hostContext.HostName,
            _hostContext.Port,
            _hostContext.IsEmbeddedDesktopAgent,
            _hostContext.ConnectedDeviceCount,
            devices.Count(d => !d.IsRevoked),
            hosts.Count,
            profiles.Count,
            buttonCount,
            actions.Count,
            version,
            etag,
            _latency.GetPercentiles());
    }

    public Task<IReadOnlyList<DeckProfile>> GetProfilesAsync(CancellationToken ct = default)
        => _profiles.GetAllAsync(ct);

    public Task SaveProfileAsync(DeckProfile profile, CancellationToken ct = default)
        => _profiles.UpsertAsync(ProfileEditor.Stamp(profile, _clock.UtcNow), ct);

    public Task DeleteProfileAsync(string profileId, CancellationToken ct = default)
        => _profiles.DeleteAsync(profileId, ct);

    public async Task<(IReadOnlyList<DeckAction> Actions, IReadOnlyList<AllowlistEntry> Allowlist)> GetActionsAndAllowlistAsync(
        CancellationToken ct = default)
    {
        var actions = await _actions.GetAllAsync(ct).ConfigureAwait(false);
        var allowlist = await _allowlist.GetAllAsync(ct).ConfigureAwait(false);
        return (actions, allowlist);
    }

    public async Task<ActionSaveResult> SaveActionAsync(
        DeckAction action,
        AllowlistEntry allowlistEntry,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(action.ActionId) || string.IsNullOrWhiteSpace(action.DisplayName))
            return new ActionSaveResult(false, "ActionId and DisplayName are required.");

        if (string.IsNullOrWhiteSpace(allowlistEntry.ExecutableOrCommand))
            return new ActionSaveResult(false, "Command, shortcut, or target path is required.");

        if (AllowlistValidator.ContainsUnsafeShellPattern(allowlistEntry.ExecutableOrCommand))
            return new ActionSaveResult(false, "Command contains forbidden shell metacharacters.");

        if (action.Kind == ActionKind.OpenUrls && !UrlList.TryParse(allowlistEntry.ExecutableOrCommand, out _, out var urlError))
            return new ActionSaveResult(false, urlError);

        if (action.Kind == ActionKind.RunAllowlistedScript)
        {
            var ext = Path.GetExtension(allowlistEntry.ExecutableOrCommand);
            if (!ext.Equals(".ps1", StringComparison.OrdinalIgnoreCase) &&
                !ext.Equals(".cmd", StringComparison.OrdinalIgnoreCase) &&
                !ext.Equals(".bat", StringComparison.OrdinalIgnoreCase))
            {
                return new ActionSaveResult(false, "Allowlisted scripts must use .ps1, .cmd, or .bat extension.");
            }

            if (string.IsNullOrWhiteSpace(allowlistEntry.ExpectedSha256))
                return new ActionSaveResult(false, "Allowlisted scripts require an Expected SHA-256 hash.");
        }

        if (action.Kind == ActionKind.MultiStepMacro)
        {
            var steps = action.MacroSteps ?? [];
            if (steps.Count == 0)
                return new ActionSaveResult(false, "Macro must contain at least one step.");
            if (steps.Count > MaxMacroSteps)
                return new ActionSaveResult(false, $"Macro cannot exceed {MaxMacroSteps} steps.");

            foreach (var step in steps)
            {
                if (string.Equals(step.ActionId, action.ActionId, StringComparison.Ordinal))
                    return new ActionSaveResult(false, "Macro cannot reference itself.");
                if (step.DelayAfterMs is < 0 or > MaxMacroDelayMs)
                    return new ActionSaveResult(false, $"Macro step delay must be between 0 and {MaxMacroDelayMs} ms.");

                var target = await _allowlist.GetByActionIdAsync(step.ActionId, ct).ConfigureAwait(false);
                if (target is null || !target.IsEnabled)
                    return new ActionSaveResult(false, $"Macro step '{step.ActionId}' must reference an enabled allowlisted action.");
                if (target.Kind == ActionKind.MultiStepMacro)
                    return new ActionSaveResult(false, "Nested macros are forbidden.");
            }
        }

        await _allowlist.UpsertAsync(allowlistEntry, ct).ConfigureAwait(false);
        await _actions.UpsertAsync(action, ct).ConfigureAwait(false);
        return new ActionSaveResult(true);
    }

    /// <summary>
    /// Turns an action on. A script action also pins the SHA-256 of the script as it is now on disk: editing the
    /// script later changes its hash, so it stops running until it is enabled again here.
    /// </summary>
    public async Task<ActionSaveResult> EnableActionAsync(string actionId, CancellationToken ct = default)
    {
        var entry = await _allowlist.GetByActionIdAsync(actionId, ct).ConfigureAwait(false);
        var action = await _actions.GetByIdAsync(actionId, ct).ConfigureAwait(false);
        if (entry is null || action is null)
            return new ActionSaveResult(false, "That action no longer exists.");
        if (entry.Kind != ActionKind.RunAllowlistedScript)
        {
            await _allowlist.UpsertAsync(entry with { IsEnabled = true }, ct).ConfigureAwait(false);
            return new ActionSaveResult(true);
        }
        if (!File.Exists(entry.ExecutableOrCommand))
            return new ActionSaveResult(false, $"Script not found: {entry.ExecutableOrCommand}. Copy the example scripts there first (scripts\\install-examples.ps1).");

        string hash;
        await using (var stream = File.OpenRead(entry.ExecutableOrCommand))
            hash = Convert.ToHexString(await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false)).ToLowerInvariant();

        await _allowlist.UpsertAsync(entry with { ExpectedSha256 = hash, IsEnabled = true }, ct).ConfigureAwait(false);
        await _actions.UpsertAsync(action with { ScriptSha256 = hash }, ct).ConfigureAwait(false);
        return new ActionSaveResult(true);
    }

    public async Task DisableActionAsync(string actionId, CancellationToken ct = default)
    {
        if (await _allowlist.GetByActionIdAsync(actionId, ct).ConfigureAwait(false) is { } entry)
            await _allowlist.UpsertAsync(entry with { IsEnabled = false }, ct).ConfigureAwait(false);
    }

    public async Task DeleteActionAsync(string actionId, CancellationToken ct = default)
    {
        await _actions.DeleteAsync(actionId, ct).ConfigureAwait(false);
        await _allowlist.DeleteAsync(actionId, ct).ConfigureAwait(false);
    }

    public Task<IReadOnlyList<PairedDevice>> GetPairedDevicesAsync(CancellationToken ct = default)
        => _devices.GetPairedDevicesAsync(ct);

    public Task<IReadOnlyList<LaptopHost>> GetHostsAsync(CancellationToken ct = default)
        => _devices.GetHostsAsync(ct);

    public async Task RevokeDeviceAsync(string deviceId, CancellationToken ct = default)
    {
        await _devices.RevokeDeviceAsync(deviceId, ct).ConfigureAwait(false);
        await _hostContext.NotifyAndDisconnectRevokedDeviceAsync(deviceId, ct).ConfigureAwait(false);
    }

    public PairingQrDisplay GeneratePairingQr()
    {
        var payload = _pairing.CreatePairingSession(
            _hostContext.HostId,
            _hostContext.HostName,
            _hostContext.CertFingerprintSha256,
            _hostContext.GetEndpoints());

        var json = JsonSerializer.Serialize(payload, ContractsJsonContext.Default.PairingQrPayload);
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(json, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(6);
        var dataUri = $"data:image/png;base64,{Convert.ToBase64String(png)}";

        return new PairingQrDisplay(payload, dataUri);
    }

    public static Task<int> ResetDefaultProfilesAsync(DefaultProfileSeeder seeder, CancellationToken ct = default)
        => seeder.SeedAsync(resetExisting: true, ct);

    public async Task<string> ExportJsonAsync(CancellationToken ct = default)
    {
        var bundle = await _portability.ExportBundleAsync(_hostContext.HostId, ct).ConfigureAwait(false);
        return JsonConfigSerializer.Serialize(bundle, indented: true);
    }

    public async Task<ConfigImportResult> ImportJsonAsync(
        string json,
        bool forceOverwrite = false,
        CancellationToken ct = default)
    {
        ConfigBundleDto? bundle;
        try
        {
            bundle = JsonConfigSerializer.Deserialize(json);
        }
        catch (JsonException)
        {
            return new ConfigImportResult(false, 0, string.Empty, 0, 0, "Invalid JSON configuration format.");
        }

        if (bundle is null)
            return new ConfigImportResult(false, 0, string.Empty, 0, 0, "Empty configuration bundle.");

        return await _portability.ImportBundleAsync(bundle, forceOverwrite, ct).ConfigureAwait(false);
    }
}
