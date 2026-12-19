using PersonalDeck.Mobile.ViewModels;

namespace PersonalDeck.Mobile.Views;

public partial class HostsPage : ResponsivePage
{
    private readonly HostsViewModel _vm;

    public HostsPage(HostsViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = _vm;
    }

    protected override void ApplyLayout(bool wide) =>
        HostList.ItemsLayout = wide
            ? new GridItemsLayout(2, ItemsLayoutOrientation.Vertical) { HorizontalItemSpacing = 10, VerticalItemSpacing = 10 }
            : new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 10 };

    private async void OnPairClicked(object? sender, EventArgs e) => await Shell.Current.GoToAsync("pair");

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _vm.LoadAsync().ConfigureAwait(true);
    }
}
