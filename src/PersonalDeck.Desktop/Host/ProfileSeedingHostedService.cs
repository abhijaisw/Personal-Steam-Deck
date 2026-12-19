using PersonalDeck.Application.Profiles;

namespace PersonalDeck.Desktop.Host;

public sealed class ProfileSeedingHostedService : IHostedService
{
    private readonly IServiceScopeFactory _scopeFactory;

    public ProfileSeedingHostedService(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var seeder = scope.ServiceProvider.GetRequiredService<DefaultProfileSeeder>();
        await seeder.SeedAsync(resetExisting: false, cancellationToken).ConfigureAwait(false);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
