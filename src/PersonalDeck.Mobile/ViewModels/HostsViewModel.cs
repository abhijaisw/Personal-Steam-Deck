using System.Collections.ObjectModel;
using System.Windows.Input;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.Interfaces;
using PersonalDeck.Mobile.Services.Connectivity;

namespace PersonalDeck.Mobile.ViewModels;

public sealed class HostListItemViewModel : ObservableBase
{
    private ConnectionState _state;
    private string _activeTransport = "None";

    public LaptopHost Host { get; }
    public string HostId => Host.HostId;
    public string HostName => Host.HostName;
    public string EndpointSummary => string.Join(", ", Host.Endpoints.Select(e => $"{e.Kind}:{e.Address}"));

    public ConnectionState State
    {
        get => _state;
        set => SetProperty(ref _state, value);
    }

    public string ActiveTransport
    {
        get => _activeTransport;
        set => SetProperty(ref _activeTransport, value);
    }

    public HostListItemViewModel(LaptopHost host, ConnectionState state, TransportKind? active)
    {
        Host = host;
        _state = state;
        _activeTransport = active?.ToString() ?? "None";
    }
}

public sealed class HostsViewModel : ObservableBase
{
    private readonly MultiHostSignalRManager _connections;
    private readonly IDeviceStore _deviceStore;

    public ObservableCollection<HostListItemViewModel> Hosts { get; } = [];
    public ICommand RefreshCommand { get; }
    public ICommand ReconnectAllCommand { get; }
    public ICommand RemoveHostCommand { get; }

    public HostsViewModel(MultiHostSignalRManager connections, IDeviceStore deviceStore)
    {
        _connections = connections;
        _deviceStore = deviceStore;

        RefreshCommand = new Command(async () => await LoadAsync().ConfigureAwait(true));
        ReconnectAllCommand = new Command(async () => await _connections.ConnectAllAsync().ConfigureAwait(true));
        RemoveHostCommand = new Command<HostListItemViewModel>(async item => await RemoveAsync(item).ConfigureAwait(true));

        _connections.HostStateChanged += (id, state, ep) =>
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                var item = Hosts.FirstOrDefault(h => h.HostId == id);
                if (item is not null)
                {
                    item.State = state;
                    item.ActiveTransport = ep?.Kind.ToString() ?? "None";
                }
            });
        };
    }

    public async Task LoadAsync()
    {
        var hosts = await _deviceStore.GetHostsAsync().ConfigureAwait(false);
        MainThread.BeginInvokeOnMainThread(() =>
        {
            Hosts.Clear();
            foreach (var h in hosts)
            {
                var session = _connections.Sessions.FirstOrDefault(s => s.Host.HostId == h.HostId);
                Hosts.Add(new HostListItemViewModel(
                    h,
                    session?.State ?? ConnectionState.Disconnected,
                    session?.ActiveEndpoint?.Kind));
            }
        });
    }

    private async Task RemoveAsync(HostListItemViewModel? item)
    {
        if (item is null)
            return;

        await _connections.RemoveHostAsync(item.HostId).ConfigureAwait(true);
        await _deviceStore.RemoveHostAsync(item.HostId).ConfigureAwait(true);
        Hosts.Remove(item);
    }
}
