using PersonalDeck.Mobile.ViewModels;

namespace PersonalDeck.Mobile.Views;

public partial class MonitorPage : ResponsivePage
{
    private readonly MonitorViewModel _vm;

    public MonitorPage(MonitorViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    protected override void ApplyLayout(bool wide)
    {
        if (wide)
        {
            Shape(Root, "Auto,Auto,Auto", "*,*");
            Place(StatusLabel, 0, 0, columnSpan: 2);
            Place(StatsGrid, 1, 0);
            Place(PowerCard, 2, 0);
            Place(DisksCard, 1, 1);
            Place(AppsCard, 2, 1);
        }
        else
        {
            Shape(Root, "Auto,Auto,Auto,Auto,Auto", "*");
            Place(StatusLabel, 0, 0);
            Place(StatsGrid, 1, 0);
            Place(DisksCard, 2, 0);
            Place(AppsCard, 3, 0);
            Place(PowerCard, 4, 0);
        }
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _vm.Start();
    }

    protected override void OnDisappearing()
    {
        _vm.Stop();
        base.OnDisappearing();
    }
}
