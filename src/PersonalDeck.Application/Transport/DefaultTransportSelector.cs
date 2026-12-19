using PersonalDeck.Core.Enums;
using PersonalDeck.Core.Interfaces;
using PersonalDeck.Core.ValueObjects;

namespace PersonalDeck.Application.Transport;

public sealed class DefaultTransportSelector : ITransportSelector
{
    public IReadOnlyList<TransportEndpoint> OrderEndpoints(
        IReadOnlyList<TransportEndpoint> endpoints,
        TransportKind? preferred = null)
    {
        return endpoints
            .Where(e => e.IsEnabled)
            .OrderBy(e => preferred.HasValue && e.Kind == preferred.Value ? 0 : 1)
            .ThenBy(e => GetDefaultRank(e.Kind))
            .ThenBy(e => e.Priority)
            .ToArray();
    }

    private static int GetDefaultRank(TransportKind kind) => kind switch
    {
        TransportKind.Usb => 0,
        TransportKind.LanWifi => 1,
        TransportKind.HybridWifiBluetooth => 2,
        TransportKind.Bluetooth => 3,
        TransportKind.PrivateVpn => 4,
        _ => 99
    };
}
