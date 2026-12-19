using PersonalDeck.Application.Profiles;
using PersonalDeck.Contracts.Profiles;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Interfaces;

namespace PersonalDeck.Mobile.Services.Data;

public sealed class MobileProfileCacheService
{
    private readonly IProfileRepository _profileRepository;
    private readonly IActionRepository _actionRepository;
    private readonly ConfigPortabilityService _portability;

    private IReadOnlyList<DeckProfile> _cachedProfiles = [];
    private Dictionary<string, DeckAction> _cachedActions = new(StringComparer.Ordinal);

    public long CachedVersion { get; private set; }
    public string? CachedETag { get; private set; }

    public IReadOnlyList<DeckProfile> Profiles => _cachedProfiles;
    public IReadOnlyList<DeckAction> Actions => [.. _cachedActions.Values.OrderBy(a => a.DisplayName, StringComparer.CurrentCultureIgnoreCase)];

    public MobileProfileCacheService(
        IProfileRepository profileRepository,
        IActionRepository actionRepository,
        ConfigPortabilityService portability)
    {
        _profileRepository = profileRepository;
        _actionRepository = actionRepository;
        _portability = portability;
    }

    public async Task LoadFromLocalCacheAsync(CancellationToken ct = default)
    {
        _cachedProfiles = await _profileRepository.GetAllAsync(ct).ConfigureAwait(false);
        var actions = await _actionRepository.GetAllAsync(ct).ConfigureAwait(false);
        _cachedActions = actions.ToDictionary(a => a.ActionId, StringComparer.Ordinal);
        (CachedVersion, CachedETag) = await _profileRepository.GetBundleVersionAsync(ct).ConfigureAwait(false);
    }

    public DeckAction? GetCachedAction(string? actionId)
        => actionId is not null && _cachedActions.TryGetValue(actionId, out var a) ? a : null;

    public async Task<bool> ApplySyncResponseAsync(SyncProfilesResponse? response, CancellationToken ct = default)
    {
        if (response is null || response.UpToDate || response.Bundle is null)
            return false;

        var result = await _portability.ImportBundleAsync(response.Bundle, forceOverwrite: true, ct).ConfigureAwait(false);
        if (result.Applied)
        {
            await LoadFromLocalCacheAsync(ct).ConfigureAwait(false);
            return true;
        }

        return false;
    }
}
