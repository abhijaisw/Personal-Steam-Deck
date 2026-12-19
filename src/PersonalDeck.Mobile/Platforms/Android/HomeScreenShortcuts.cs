using Android.Content;
using Android.Graphics;
using Color = Android.Graphics.Color;
using Paint = Android.Graphics.Paint;
using AndroidX.Core.Content.PM;
using AndroidX.Core.Graphics;
using AndroidX.Core.Graphics.Drawable;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.ValueObjects;

namespace PersonalDeck.Mobile.Platforms.Android;

/// <summary>Pins a deck button to the home screen. Tapping it opens the app and presses that button.</summary>
public static class HomeScreenShortcuts
{
    public const string ExtraHostId = "personaldeck.host";
    public const string ExtraProfileId = "personaldeck.profile";
    public const string ExtraButtonId = "personaldeck.button";
    private const string ExtraKey = "personaldeck.key";

    // The launcher activity is open to every app, so a shortcut also carries a random key that only this install
    // knows (kept in the app's private storage). Without it, any app could press deck buttons.
    private static string ShortcutKey
    {
        get
        {
            var key = Preferences.Default.Get("shortcut-key", string.Empty);
            if (key.Length == 0)
            {
                key = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
                Preferences.Default.Set("shortcut-key", key);
            }
            return key;
        }
    }

    public static bool TryPin(string hostId, string profileId, DeckButton button)
    {
        var context = global::Android.App.Application.Context;
        if (!ShortcutManagerCompat.IsRequestPinShortcutSupported(context))
            return false;

        var intent = new Intent(context, typeof(MainActivity));
        intent.SetAction(Intent.ActionView);
        intent.PutExtra(ExtraHostId, hostId);
        intent.PutExtra(ExtraProfileId, profileId);
        intent.PutExtra(ExtraButtonId, button.ButtonId);
        intent.PutExtra(ExtraKey, ShortcutKey);

        var builder = new ShortcutInfoCompat.Builder(context, $"button-{hostId}-{profileId}-{button.ButtonId}");
        builder.SetShortLabel(button.Label);
        builder.SetIcon(IconCompat.CreateWithBitmap(DrawIcon(button.Style)));
        builder.SetIntent(intent);
        var shortcut = builder.Build();
        return ShortcutManagerCompat.RequestPinShortcut(context, shortcut, null);
    }

    /// <summary>Reads a shortcut's button from the intent that opened the app, or null for a normal launch or a forged intent.</summary>
    public static (string HostId, string ProfileId, string ButtonId)? Read(Intent? intent)
    {
        var key = intent?.GetStringExtra(ExtraKey);
        if (key is null || !System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.ASCII.GetBytes(key), System.Text.Encoding.ASCII.GetBytes(ShortcutKey)))
            return null;

        var host = intent?.GetStringExtra(ExtraHostId);
        var profile = intent?.GetStringExtra(ExtraProfileId);
        var button = intent?.GetStringExtra(ExtraButtonId);
        return host is null || profile is null || button is null ? null : (host, profile, button);
    }

    // A circle in the button's colour with its icon (or first letter) in the middle.
    private static Bitmap DrawIcon(ButtonStyle style)
    {
        const int size = 192;
        var bitmap = Bitmap.CreateBitmap(size, size, Bitmap.Config.Argb8888!)!;
        using var canvas = new Canvas(bitmap);
        using var fill = new Paint(PaintFlags.AntiAlias) { Color = ParseColor(style.BackgroundHex, "#4F46E5") };
        canvas.DrawCircle(size / 2f, size / 2f, size / 2f, fill);

        var foreground = ParseColor(style.ForegroundHex, "#FFFFFF");
        if (DeckIcons.Find(style.IconName) is { } data)
        {
            using var path = PathParser.CreatePathFromPathData(data);
            using var stroke = new Paint(PaintFlags.AntiAlias) { Color = foreground, StrokeWidth = 2, StrokeCap = Paint.Cap.Round, StrokeJoin = Paint.Join.Round };
            stroke.SetStyle(Paint.Style.Stroke);
            float scale = size * 0.5f / DeckIcons.ViewBoxSize;
            canvas.Translate(size * 0.25f, size * 0.25f);
            canvas.Scale(scale, scale);
            canvas.DrawPath(path!, stroke);
        }
        return bitmap;
    }

    private static Color ParseColor(string hex, string fallback)
    {
        try { return Color.ParseColor(hex); }
        catch (Java.Lang.IllegalArgumentException) { return Color.ParseColor(fallback); }
    }
}
