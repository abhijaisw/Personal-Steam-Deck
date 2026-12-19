using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Content.Res;
using Android.OS;
using AndroidX.Core.View;
using PersonalDeck.Mobile.Platforms.Android;
using PersonalDeck.Mobile.ViewModels;

namespace PersonalDeck.Mobile;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        ApplySystemBars(Resources!.Configuration!);
        if (savedInstanceState is null)
            PressShortcutButton(Intent);
    }

    // The app is already open (single top) and a home-screen shortcut was tapped.
    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        PressShortcutButton(intent);
    }

    private static void PressShortcutButton(Intent? intent)
    {
        if (HomeScreenShortcuts.Read(intent) is not { } target)
            return;
        if (IPlatformApplication.Current?.Services.GetService(typeof(DeckViewModel)) is not DeckViewModel deck)
            return;

        intent!.RemoveExtra(HomeScreenShortcuts.ExtraButtonId); // don't press again if Android re-delivers the intent
        Shell.Current?.GoToAsync("//deck");
        _ = deck.PressFromShortcutAsync(target.HostId, target.ProfileId, target.ButtonId);
    }

    public override void OnConfigurationChanged(Configuration newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        ApplySystemBars(newConfig);
    }

    // Status bar blends into the page (colours in values/ and values-night/colors.xml). In landscape it hides, to give
    // the deck the full height; a swipe from the top edge shows it for a moment.
    private void ApplySystemBars(Configuration config)
    {
        if (Window is null)
            return;

        if (WindowCompat.GetInsetsController(Window, Window.DecorView) is not { } bars)
            return;

        bool dark = (config.UiMode & UiMode.NightMask) == UiMode.NightYes;
        // The activity is not recreated on a theme switch, so colour and icon tint must change together here.
        // (Android 15+ draws the page behind a transparent status bar, so only the tint matters there.)
        if (!OperatingSystem.IsAndroidVersionAtLeast(35))
            Window.SetStatusBarColor(Android.Graphics.Color.ParseColor(dark ? "#0B1020" : "#F4F5FB"));
        bars.AppearanceLightStatusBars = !dark;
        bars.SystemBarsBehavior = WindowInsetsControllerCompat.BehaviorShowTransientBarsBySwipe;

        if (config.Orientation == Android.Content.Res.Orientation.Landscape)
            bars.Hide(WindowInsetsCompat.Type.StatusBars());
        else
            bars.Show(WindowInsetsCompat.Type.StatusBars());
    }
}
