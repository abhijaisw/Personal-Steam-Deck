using PersonalDeck.Mobile.ViewModels;
using ZXing.Net.Maui;

namespace PersonalDeck.Mobile.Views;

public partial class PairingPage : ContentPage
{
    private readonly PairingViewModel _vm;

    public PairingPage(PairingViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = _vm;
    }

    private async void OnBackClicked(object? sender, EventArgs e) => await Shell.Current.GoToAsync("..");

    protected override void OnAppearing()
    {
        base.OnAppearing();
        BarcodeView.IsDetecting = true;
    }

    protected override void OnDisappearing()
    {
        BarcodeView.IsDetecting = false;
        base.OnDisappearing();
    }

    private void OnBarcodesDetected(object? sender, BarcodeDetectionEventArgs e)
    {
        var first = e.Results?.FirstOrDefault()?.Value;
        if (string.IsNullOrWhiteSpace(first))
            return;

        MainThread.BeginInvokeOnMainThread(() =>
        {
            BarcodeView.IsDetecting = false;
            _vm.ProcessQrText(first);
        });
    }
}
