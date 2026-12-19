using Microsoft.Extensions.DependencyInjection;
using PersonalDeck.Application.Pairing;
using PersonalDeck.Core.Interfaces;
using PersonalDeck.Infrastructure.Persistence;
using PersonalDeck.Infrastructure.Security;

namespace PersonalDeck.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddPersonalDeckInfrastructure(
        this IServiceCollection services,
        string sqliteConnectionString)
    {
        var factory = new SqliteConnectionFactory(sqliteConnectionString);
        SqliteSchemaInitializer.EnsureInitialized(factory);

        services.AddSingleton(factory);
        services.AddSingleton<ITokenIssuer, CryptoTokenIssuer>();

        services.AddScoped<IProfileRepository, SqliteProfileRepository>();
        services.AddScoped<IActionRepository, SqliteActionRepository>();
        services.AddScoped<IAllowlistRepository, SqliteAllowlistRepository>();
        services.AddSingleton<IDeviceStore, SqliteDeviceStore>();

        return services;
    }
}
