using PersonalDeck.Mobile.ViewModels;

namespace PersonalDeck.Mobile.Views;

public partial class MediaPage : ResponsivePage
{
    private readonly MediaViewModel _vm;

    public MediaPage(MediaViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    protected override void ApplyLayout(bool wide)
    {
        Shape(Root, wide ? "Auto,Auto" : "Auto,Auto,Auto", wide ? "*,*" : "*");
        Place(StatusLabel, 0, 0, columnSpan: wide ? 2 : 1);
        Place(NowPlayingCard, 1, 0);
        Place(VolumeCard, wide ? 1 : 2, wide ? 1 : 0);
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
