using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using PersonalDeck.Contracts.Hubs;
using PersonalDeck.Desktop.Api;
using PersonalDeck.Desktop.Configuration;
using PersonalDeck.Desktop.Host;
using PersonalDeck.Desktop.Hubs;
using PersonalDeck.Desktop.UI;

var builder = WebApplication.CreateBuilder(args);
DesktopServerBuilder.ConfigureBuilder(builder);

var app = builder.Build();
ConfigurePipeline(app);

var options = app.Services.GetRequiredService<IOptions<DesktopAgentOptions>>().Value;
var isTestHost = app.Environment.IsEnvironment("Testing");

if (options.EnableTrayUi && !isTestHost && Environment.UserInteractive)
{
    System.Windows.Forms.Application.SetHighDpiMode(HighDpiMode.SystemAware);
    System.Windows.Forms.Application.EnableVisualStyles();
    System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);

    await app.StartAsync().ConfigureAwait(false);

    TrayApplicationContext? tray = null;
    tray = new TrayApplicationContext(
        app,
        restartServerAsync: async () =>
        {
            await app.StopAsync().ConfigureAwait(false);
            await app.DisposeAsync().ConfigureAwait(false);

            var newBuilder = WebApplication.CreateBuilder(args);
            DesktopServerBuilder.ConfigureBuilder(newBuilder);
            app = newBuilder.Build();
            ConfigurePipeline(app);
            await app.StartAsync().ConfigureAwait(false);
            tray?.UpdateHostInstance(app);
        },
        stopServerAsync: async () =>
        {
            await app.StopAsync().ConfigureAwait(false);
            await app.DisposeAsync().ConfigureAwait(false);
        });

    System.Windows.Forms.Application.Run(tray);
}
else
{
    await app.RunAsync().ConfigureAwait(false);
}

static void ConfigurePipeline(WebApplication webApp)
{
    webApp.UseAuthentication();
    webApp.UseAuthorization();
    webApp.UseAntiforgery();

    var baseWwwRoot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
    if (Directory.Exists(baseWwwRoot))
    {
        webApp.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(baseWwwRoot)
        });
    }

    webApp.MapStaticAssets();
    webApp.MapDesktopApiEndpoints();
    webApp.MapHub<PersonalDeckHub>(DeckProtocolConstants.HubRoute);
    webApp.MapRazorComponents<PersonalDeck.Web.Components.App>()
          .AddInteractiveServerRenderMode()
          .RequireAuthorization("LocalAdminOrDevice");
}

public partial class Program;
