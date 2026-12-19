namespace PersonalDeck.Mobile;

public partial class AppShell : Shell
{
	public AppShell()
	{
		InitializeComponent();
		Routing.RegisterRoute("pair", typeof(Views.PairingPage));
	}
}
