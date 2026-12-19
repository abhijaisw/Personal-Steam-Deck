using Google.Android.Material.BottomNavigation;
using Google.Android.Material.Navigation;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Controls.Platform.Compatibility;

namespace PersonalDeck.Mobile.Platforms.Android;

/// <summary>Bottom tabs show only their icons; the tab title remains the accessible name.</summary>
internal sealed class IconOnlyShellRenderer : ShellRenderer
{
    protected override IShellBottomNavViewAppearanceTracker CreateBottomNavViewAppearanceTracker(ShellItem shellItem) =>
        new IconOnlyTracker(this, shellItem);

    private sealed class IconOnlyTracker(IShellContext context, ShellItem item)
        : ShellBottomNavViewAppearanceTracker(context, item)
    {
        public override void SetAppearance(BottomNavigationView bottomView, IShellAppearanceElement appearance)
        {
            base.SetAppearance(bottomView, appearance);
            bottomView.LabelVisibilityMode = NavigationBarView.LabelVisibilityUnlabeled;
        }

        public override void ResetAppearance(BottomNavigationView bottomView)
        {
            base.ResetAppearance(bottomView);
            bottomView.LabelVisibilityMode = NavigationBarView.LabelVisibilityUnlabeled;
        }
    }
}
