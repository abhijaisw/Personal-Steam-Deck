using PersonalDeck.Application.Profiles;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Interfaces;
using PersonalDeck.Core.ValueObjects;

namespace PersonalDeck.Application.Tests;

internal sealed class InMemoryProfileRepository : IProfileRepository
{
    private readonly Dictionary<string, DeckProfile> _profiles = new(StringComparer.Ordinal);
    private long _version;

    public Task<IReadOnlyList<DeckProfile>> GetAllAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<DeckProfile>>(_profiles.Values.OrderBy(p => p.SortOrder).ToArray());

    public Task<DeckProfile?> GetByIdAsync(string profileId, CancellationToken ct = default)
        => Task.FromResult(_profiles.TryGetValue(profileId, out var p) ? p : null);

    public Task UpsertAsync(DeckProfile profile, CancellationToken ct = default)
    {
        _profiles[profile.ProfileId] = profile;
        _version++;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string profileId, CancellationToken ct = default)
    {
        _profiles.Remove(profileId);
        _version++;
        return Task.CompletedTask;
    }

    public Task<(long Version, string ETag)> GetBundleVersionAsync(CancellationToken ct = default)
        => Task.FromResult((_version, $"etag-{_version}"));
}

public sealed class DefaultProfileSeederTests
{
    [Fact]
    public async Task SeedAsync_SeedsAll8ProfilesIdempotently_WithoutOverwritingCustomizations()
    {
        var profiles = new InMemoryProfileRepository();
        var actions = new InMemoryActionRepository();
        var allowlist = new InMemoryAllowlistRepository();
        var clock = new FakeClock();

        var seeder = new DefaultProfileSeeder(profiles, actions, allowlist, clock);

        var firstCount = await seeder.SeedAsync();
        Assert.Equal(8, firstCount);

        var allProfiles = await profiles.GetAllAsync();
        Assert.Equal(8, allProfiles.Count);
        Assert.Contains(allProfiles, p => p.Name == "Microsoft Teams");
        Assert.Contains(allProfiles, p => p.Name == "Development");
        Assert.Contains(allProfiles, p => p.Name == "Git / GitHub");
        Assert.Contains(allProfiles, p => p.Name == "Docker");
        Assert.Contains(allProfiles, p => p.Name == "My Project");
        Assert.Contains(allProfiles, p => p.Name == "Web API");
        Assert.Contains(allProfiles, p => p.Name == "Chrome");
        Assert.Contains(allProfiles, p => p.Name == "Windows Controls");

        // Customize Microsoft Teams profile
        var teams = await profiles.GetByIdAsync("teams");
        Assert.NotNull(teams);
        await profiles.UpsertAsync(teams with { Name = "My Custom Teams" });

        // Second seed must NOT overwrite customization
        var secondCount = await seeder.SeedAsync(resetExisting: false);
        Assert.Equal(0, secondCount);
        var teamsAfter = await profiles.GetByIdAsync("teams");
        Assert.Equal("My Custom Teams", teamsAfter!.Name);

        // Explicit reset restores default
        var resetCount = await seeder.SeedAsync(resetExisting: true);
        Assert.Equal(8, resetCount);
        var teamsReset = await profiles.GetByIdAsync("teams");
        Assert.Equal("Microsoft Teams", teamsReset!.Name);
    }
}
