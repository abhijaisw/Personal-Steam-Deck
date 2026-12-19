using Microsoft.Extensions.DependencyInjection;
using PersonalDeck.Web.Services;

namespace PersonalDeck.Web;

public static class DependencyInjection
{
    public static IServiceCollection AddPersonalDeckWebDashboard(this IServiceCollection services)
    {
        services.AddRazorComponents()
            .AddInteractiveServerComponents();

        services.AddAntiforgery();
        services.AddScoped<DashboardService>();
        return services;
    }
}
