using System.Windows.Input;
using PersonalDeck.Contracts.Pairing;
using PersonalDeck.Mobile.Services.Connectivity;
using PersonalDeck.Mobile.Services.Pairing;

namespace PersonalDeck.Mobile.ViewModels;

public sealed class PairingViewModel : ObservableBase
{
    private readonly QrPairingService _pairingService;
    private readonly MultiHostSignalRManager _connections;

    private string _manualQrJson = string.Empty;
    private PairingQrPayload? _pendingPayload;
    private string _statusMessage = "Point camera at the QR code on PersonalDeck.Desktop.";
    private bool _isBusy;

    public string ManualQrJson
    {
        get => _manualQrJson;
        set => SetProperty(ref _manualQrJson, value);
    }

    public PairingQrPayload? PendingPayload
    {
        get => _pendingPayload;
        private set
        {
            if (SetProperty(ref _pendingPayload, value))
            {
                OnPropertyChanged(nameof(HasPendingConfirmation));
                OnPropertyChanged(nameof(ConfirmationSummary));
            }
        }
    }

    public bool HasPendingConfirmation => PendingPayload is not null;

    public string ConfirmationSummary => PendingPayload is null
        ? string.Empty
        : $"Pair with '{PendingPayload.HostName}'?\nSAS Code: {PendingPayload.SasCode}\nCert: {PendingPayload.CertFingerprintSha256[..16]}...";

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    public ICommand ParseManualCommand { get; }
    public ICommand ConfirmPairCommand { get; }
    public ICommand CancelPairCommand { get; }

    public PairingViewModel(QrPairingService pairingService, MultiHostSignalRManager connections)
    {
        _pairingService = pairingService;
        _connections = connections;

        ParseManualCommand = new Command(() => ProcessQrText(ManualQrJson));
        ConfirmPairCommand = new Command(async () => await ConfirmPairAsync().ConfigureAwait(true));
        CancelPairCommand = new Command(() => PendingPayload = null);
    }

    public void ProcessQrText(string qrText)
    {
        if (_pairingService.TryParseQrPayload(qrText, out var payload, out var error) && payload is not null)
        {
            PendingPayload = payload;
            StatusMessage = $"Scanned '{payload.HostName}'. Verify SAS code and confirm.";
        }
        else
        {
            PendingPayload = null;
            StatusMessage = error ?? "Invalid QR code.";
        }
    }

    private async Task ConfirmPairAsync()
    {
        if (PendingPayload is null || IsBusy)
            return;

        IsBusy = true;
        StatusMessage = $"Pairing with {PendingPayload.HostName}...";

        try
        {
            var deviceName = $"{DeviceInfo.Manufacturer} {DeviceInfo.Model}".Trim();
            if (string.IsNullOrWhiteSpace(deviceName))
                deviceName = "Android Device";

            var outcome = await _pairingService.PairAsync(PendingPayload, deviceName).ConfigureAwait(true);
            if (outcome.Success && outcome.Host is not null)
            {
                _connections.RegisterHost(outcome.Host, setActive: true);
                _ = _connections.ConnectAllAsync();
                PendingPayload = null;
                ManualQrJson = string.Empty;
                StatusMessage = $"Paired with {outcome.Host.HostName}!";
            }
            else
            {
                StatusMessage = outcome.ErrorMessage ?? "Pairing failed.";
            }
        }
        finally
        {
            IsBusy = false;
        }
    }
}
