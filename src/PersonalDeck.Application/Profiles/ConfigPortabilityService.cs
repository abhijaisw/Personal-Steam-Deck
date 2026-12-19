using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PersonalDeck.Contracts.Profiles;
using PersonalDeck.Contracts.Serialization;
using PersonalDeck.Core.Interfaces;

namespace PersonalDeck.Application.Profiles;

public sealed record ConfigImportResult(
    bool Applied,
    long ResultingVersion,
    string ResultingETag,
    int ImportedProfiles,
    int ImportedActions,
    string? Message = null);

public sealed class ConfigPortabilityService
{
    public const int CurrentSchemaVersion = 1;

    private readonly IProfileRepository _profileRepository;
    private readonly IActionRepository _actionRepository;
    private readonly IClock _clock;

    public ConfigPortabilityService(
        IProfileRepository profileRepository,
        IActionRepository actionRepository,
        IClock clock)
    {
        _profileRepository = profileRepository;
        _actionRepository = actionRepository;
        _clock = clock;
    }

    public async Task<ConfigBundleDto> ExportBundleAsync(
        string sourceHostId,
        CancellationToken ct = default)
    {
        var profiles = await _profileRepository.GetAllAsync(ct).ConfigureAwait(false);
        var actions = await _actionRepository.GetAllAsync(ct).ConfigureAwait(false);
        var (version, repoETag) = await _profileRepository.GetBundleVersionAsync(ct).ConfigureAwait(false);

        var profileDtos = profiles.OrderBy(p => p.SortOrder).Select(ProfileMapper.ToDto).ToArray();
        var actionDtos = actions.OrderBy(a => a.ActionId, StringComparer.Ordinal).Select(ProfileMapper.ToDto).ToArray();

        var eTag = string.IsNullOrWhiteSpace(repoETag)
            ? ComputeBundleETag(profileDtos, actionDtos)
            : repoETag;

        return new ConfigBundleDto(
            CurrentSchemaVersion,
            version,
            eTag,
            _clock.UtcTicks,
            sourceHostId,
            profileDtos,
            actionDtos);
    }

    public async Task<SyncProfilesResponse> CheckSyncAsync(
        SyncProfilesRequest request,
        string hostId,
        CancellationToken ct = default)
    {
        var (currentVersion, currentETag) = await _profileRepository.GetBundleVersionAsync(ct).ConfigureAwait(false);

        if (request.KnownConfigVersion == currentVersion &&
            !string.IsNullOrWhiteSpace(request.KnownETag) &&
            string.Equals(request.KnownETag, currentETag, StringComparison.Ordinal))
        {
            return new SyncProfilesResponse(UpToDate: true, Bundle: null);
        }

        var bundle = await ExportBundleAsync(hostId, ct).ConfigureAwait(false);
        return new SyncProfilesResponse(UpToDate: false, Bundle: bundle);
    }

    public async Task<ConfigImportResult> ImportBundleAsync(
        ConfigBundleDto bundle,
        bool forceOverwrite = false,
        CancellationToken ct = default)
    {
        if (bundle.SchemaVersion != CurrentSchemaVersion)
        {
            return new ConfigImportResult(
                false, 0, string.Empty, 0, 0,
                $"Unsupported schema version {bundle.SchemaVersion}. Expected {CurrentSchemaVersion}.");
        }

        var (localVersion, localETag) = await _profileRepository.GetBundleVersionAsync(ct).ConfigureAwait(false);

        if (!forceOverwrite &&
            bundle.ConfigVersion < localVersion)
        {
            return new ConfigImportResult(
                false, localVersion, localETag, 0, 0,
                $"Incoming config version {bundle.ConfigVersion} is older than local version {localVersion}.");
        }

        if (!forceOverwrite &&
            bundle.ConfigVersion == localVersion &&
            string.Equals(bundle.ETag, localETag, StringComparison.Ordinal))
        {
            return new ConfigImportResult(
                true, localVersion, localETag, 0, 0,
                "Configuration already up to date.");
        }

        foreach (var actionDto in bundle.Actions)
        {
            await _actionRepository.UpsertAsync(ProfileMapper.ToEntity(actionDto), ct).ConfigureAwait(false);
        }

        foreach (var profileDto in bundle.Profiles)
        {
            await _profileRepository.UpsertAsync(ProfileMapper.ToEntity(profileDto), ct).ConfigureAwait(false);
        }

        var (newVersion, newETag) = await _profileRepository.GetBundleVersionAsync(ct).ConfigureAwait(false);

        return new ConfigImportResult(
            true,
            newVersion,
            newETag,
            bundle.Profiles.Count,
            bundle.Actions.Count,
            "Configuration imported successfully.");
    }

    public static string ComputeBundleETag(
        IReadOnlyList<ProfileDto> profiles,
        IReadOnlyList<ActionDto> actions)
    {
        var canonical = JsonSerializer.Serialize(
            new ConfigBundleDto(CurrentSchemaVersion, 0, string.Empty, 0, string.Empty, profiles, actions),
            ContractsJsonContext.Default.ConfigBundleDto);

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
