using Microsoft.Extensions.DependencyInjection;

namespace PersonalDeck.Mobile;

public partial class App : Microsoft.Maui.Controls.Application
{
	public App()
	{
		InitializeComponent();
	}

	protected override void OnSleep()
	{
		ViewModels.PollingViewModel.IsAppInBackground = true;
		IPlatformApplication.Current?.Services.GetService<ViewModels.TrackpadViewModel>()?.ReleaseDrag();
		base.OnSleep();
	}

	protected override void OnResume()
	{
		ViewModels.PollingViewModel.IsAppInBackground = false;
		base.OnResume();
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		return new Window(new AppShell());
	}
}