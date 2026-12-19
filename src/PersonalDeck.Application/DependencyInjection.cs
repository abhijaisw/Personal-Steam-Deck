using Microsoft.Extensions.DependencyInjection;
using PersonalDeck.Application.Actions;
using PersonalDeck.Application.Pairing;
using PersonalDeck.Application.Profiles;
using PersonalDeck.Application.Telemetry;
using PersonalDeck.Application.Time;
using PersonalDeck.Application.Transport;
using PersonalDeck.Core.Interfaces;

namespace PersonalDeck.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddPersonalDeckApplication(this IServiceCollection services)
    {
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton(_ => new IdempotencyRingBuffer(256));
        services.AddSingleton<ButtonDebounceGuard>();
        services.AddSingleton(_ => new LatencyTracker(1024));
        services.AddSingleton<ITransportSelector, DefaultTransportSelector>();

        services.AddScoped<AllowlistValidator>();
        services.AddScoped<ActionDispatchService>();
        services.AddScoped<ConfigPortabilityService>();
        services.AddScoped<DefaultProfileSeeder>();
        services.AddSingleton<PairingOrchestrator>();

        return services;
    }
}
