using PersonalDeck.Mobile.ViewModels;

namespace PersonalDeck.Mobile.Views;

public partial class TrackpadPage : ResponsivePage
{
    private readonly TrackpadViewModel _vm;
    private double _lastX, _lastY, _lastScrollY;

    public TrackpadPage(TrackpadViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    protected override void ApplyLayout(bool wide)
    {
        if (wide)
        {
            Shape(Root, "Auto,*", "1.4*,*");
            Place(NoticeStack, 0, 0, columnSpan: 2);
            Place(PadPane, 1, 0);
            Place(ToolsPane, 1, 1);
        }
        else
        {
            Shape(Root, "Auto,*,Auto", "*");
            Place(NoticeStack, 0, 0);
            Place(PadPane, 1, 0);
            Place(ToolsPane, 2, 0);
        }
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _vm.Start();
    }

    protected override void OnDisappearing()
    {
        _vm.ReleaseDrag();
        _vm.Stop();
        base.OnDisappearing();
    }

    // Pan reports totals since the finger went down; the laptop wants the change since the last event.
    private void OnPadPanned(object? sender, PanUpdatedEventArgs e)
    {
        if (e.StatusType == GestureStatus.Started)
            (_lastX, _lastY) = (0, 0);
        if (e.StatusType != GestureStatus.Running)
            return;

        _vm.Move(e.TotalX - _lastX, e.TotalY - _lastY);
        (_lastX, _lastY) = (e.TotalX, e.TotalY);
    }

    private void OnScrollPanned(object? sender, PanUpdatedEventArgs e)
    {
        if (e.StatusType == GestureStatus.Started)
            _lastScrollY = 0;
        if (e.StatusType != GestureStatus.Running)
            return;

        _vm.Scroll(e.TotalY - _lastScrollY);
        _lastScrollY = e.TotalY;
    }
}
