using MessagePack;
using PersonalDeck.Application.Profiles;
using PersonalDeck.Application.Time;
using PersonalDeck.Contracts.Messages;
using PersonalDeck.Contracts.Profiles;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.ValueObjects;
using PersonalDeck.Infrastructure.Persistence;
using PersonalDeck.Infrastructure.Portability;

namespace PersonalDeck.Infrastructure.Tests;

public sealed class ConfigVersioningAndSerializationTests : IDisposable
{
    private readonly string _dbA = Path.Combine(Path.GetTempPath(), $"pd_a_{Guid.NewGuid():N}.db");
    private readonly string _dbB = Path.Combine(Path.GetTempPath(), $"pd_b_{Guid.NewGuid():N}.db");

    [Fact]
    public async Task ConfigPortability_RoundTripsAndDetectsVersionConflicts()
    {
        var factoryA = new SqliteConnectionFactory($"Data Source={_dbA};Pooling=False");
        var factoryB = new SqliteConnectionFactory($"Data Source={_dbB};Pooling=False");
        SqliteSchemaInitializer.EnsureInitialized(factoryA);
        SqliteSchemaInitializer.EnsureInitialized(factoryB);

        var clock = new SystemClock();
        var profRepoA = new SqliteProfileRepository(factoryA);
        var actRepoA = new SqliteActionRepository(factoryA);
        var serviceA = new ConfigPortabilityService(profRepoA, actRepoA, clock);

        await actRepoA.UpsertAsync(new DeckAction("teams.mute", "Mute", ActionKind.KeyboardShortcut, "teams.mute"));
        await profRepoA.UpsertAsync(new DeckProfile(
            "teams",
            "Microsoft Teams",
            "Meeting controls",
            GridLayout.Default,
            [new DeckButton("b1", 0, 0, "Mute", new ButtonStyle(), ActionId: "teams.mute")],
            [],
            SortOrder: 0,
            Version: 1,
            UpdatedUtc: clock.UtcNow,
            ContentHash: "h1"));

        var exported = await serviceA.ExportBundleAsync("office-laptop");
        var json = JsonConfigSerializer.Serialize(exported);
        var deserialized = JsonConfigSerializer.Deserialize(json);

        Assert.NotNull(deserialized);
        Assert.Single(deserialized.Profiles);
        Assert.Single(deserialized.Actions);

        // Sync check on A with matching version+ETag -> UpToDate
        var upToDate = await serviceA.CheckSyncAsync(new SyncProfilesRequest(exported.ConfigVersion, exported.ETag), "office-laptop");
        Assert.True(upToDate.UpToDate);
        Assert.Null(upToDate.Bundle);

        // Import into B (personal laptop)
        var profRepoB = new SqliteProfileRepository(factoryB);
        var actRepoB = new SqliteActionRepository(factoryB);
        var serviceB = new ConfigPortabilityService(profRepoB, actRepoB, clock);

        var importResult = await serviceB.ImportBundleAsync(deserialized);
        Assert.True(importResult.Applied);
        Assert.Equal(1, importResult.ImportedProfiles);
        Assert.Equal(1, importResult.ImportedActions);

        // Attempting to import an older version (0 < 1) without forceOverwrite is rejected
        var staleBundle = deserialized with { ConfigVersion = 0 };
        var staleImport = await serviceB.ImportBundleAsync(staleBundle, forceOverwrite: false);
        Assert.False(staleImport.Applied);
        Assert.Contains("older", staleImport.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void MessagePack_ExecuteButtonRequest_IsCompactAndRoundTrips()
    {
        var req = new ExecuteButtonRequest(Guid.NewGuid(), "btn-1", "teams.mute", DateTimeOffset.UtcNow.UtcTicks);
        var bytes = MessagePackSerializer.Serialize(req);
        var restored = MessagePackSerializer.Deserialize<ExecuteButtonRequest>(bytes);

        Assert.True(bytes.Length < 100, $"Expected compact MessagePack payload < 100 bytes, got {bytes.Length}.");
        Assert.Equal(req, restored);
    }

    public void Dispose()
    {
        foreach (var path in new[] { _dbA, _dbB })
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
                // Ignore temp cleanup locks
            }
        }
    }
}
