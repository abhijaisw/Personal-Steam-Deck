using Microsoft.Extensions.Logging;
using PersonalDeck.Application;
using PersonalDeck.Infrastructure;
using PersonalDeck.Mobile.Services.Connectivity;
using PersonalDeck.Mobile.Services.Data;
using PersonalDeck.Mobile.Services.Pairing;
using PersonalDeck.Mobile.Services.Platform;
using PersonalDeck.Mobile.Services.Security;
using PersonalDeck.Mobile.ViewModels;
using PersonalDeck.Mobile.Views;
using ZXing.Net.Maui.Controls;

namespace PersonalDeck.Mobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .UseBarcodeReader()
#if ANDROID
            .ConfigureMauiHandlers(handlers => handlers.AddHandler<Shell, PersonalDeck.Mobile.Platforms.Android.IconOnlyShellRenderer>())
#endif
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        var dbPath = Path.Combine(FileSystem.AppDataDirectory, "personaldeck_mobile.db");
        builder.Services.AddPersonalDeckApplication();
        builder.Services.AddPersonalDeckInfrastructure($"Data Source={dbPath};Pooling=True");

        builder.Services.AddSingleton<ISecureTokenVault, MauiSecureTokenVault>();
#if ANDROID
        builder.Services.AddSingleton<Func<string, IButtonTransport>>(sp => hostId =>
            new PersonalDeck.Mobile.Platforms.Android.BluetoothRfcommTransportChannel(sp.GetRequiredService<ISecureTokenVault>(), hostId));
#endif
        builder.Services.AddSingleton<MultiHostSignalRManager>();
        builder.Services.AddSingleton<MobileProfileCacheService>();
        builder.Services.AddSingleton<QrPairingService>();
        builder.Services.AddSingleton<CompanionClient>();

        builder.Services.AddSingleton<DeckViewModel>();
        builder.Services.AddTransient<HostsViewModel>();
        builder.Services.AddTransient<PairingViewModel>();
        builder.Services.AddSingleton<TrackpadViewModel>();
        builder.Services.AddSingleton<MonitorViewModel>();
        builder.Services.AddSingleton<MediaViewModel>();

        builder.Services.AddSingleton<DeckPage>();
        builder.Services.AddTransient<HostsPage>();
        builder.Services.AddTransient<PairingPage>();
        builder.Services.AddSingleton<TrackpadPage>();
        builder.Services.AddSingleton<MonitorPage>();
        builder.Services.AddSingleton<MediaPage>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        var mauiApp = builder.Build();

        // Automatically trigger non-blocking reconnect on Android network changes
        var connManager = mauiApp.Services.GetRequiredService<MultiHostSignalRManager>();
        Connectivity.Current.ConnectivityChanged += (_, args) =>
        {
            if (args.NetworkAccess == NetworkAccess.Internet || args.NetworkAccess == NetworkAccess.Local)
                _ = connManager.ConnectAllAsync();
        };

        // A laptop can come back on its own (agent restart, waking from sleep), and SignalR stops retrying after
        // a few seconds, so keep trying while the app is open and a laptop is offline.
        _ = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
            while (await timer.WaitForNextTickAsync().ConfigureAwait(false))
            {
                if (PollingViewModel.IsAppInBackground
                    || !connManager.Sessions.Any(s => s.NeedsReconnect))
                    continue;
                try { await connManager.ConnectAllAsync().ConfigureAwait(false); }
                catch (Exception) { /* next tick tries again */ }
            }
        });

        return mauiApp;
    }
}
