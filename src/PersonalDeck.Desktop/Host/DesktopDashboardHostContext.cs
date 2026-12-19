using System.Runtime.Versioning;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using PersonalDeck.Contracts.Hubs;
using PersonalDeck.Core.ValueObjects;
using PersonalDeck.Desktop.Configuration;
using PersonalDeck.Desktop.Hubs;
using PersonalDeck.Desktop.Security;
using PersonalDeck.Web.Services;

namespace PersonalDeck.Desktop.Host;

[SupportedOSPlatform("windows")]
public sealed class DesktopDashboardHostContext : IDashboardHostContext
{
    private readonly HostIdentityAndCertProvider _identity;
    private readonly IOptions<DesktopAgentOptions> _options;
    private readonly HubConnectionRegistry _registry;
    private readonly IHubContext<PersonalDeckHub, IPersonalDeckClient> _hubContext;

    public DesktopDashboardHostContext(
        HostIdentityAndCertProvider identity,
        IOptions<DesktopAgentOptions> options,
        HubConnectionRegistry registry,
        IHubContext<PersonalDeckHub, IPersonalDeckClient> hubContext)
    {
        _identity = identity;
        _options = options;
        _registry = registry;
        _hubContext = hubContext;
    }

    public string HostId => _identity.HostId;
    public string HostName => _options.Value.HostName;
    public int Port => _options.Value.Port;
    public string CertFingerprintSha256 => _identity.CertFingerprintSha256;
    public int ConnectedDeviceCount => _registry.ConnectedDeviceCount;
    public bool IsEmbeddedDesktopAgent => true;

    public IReadOnlyList<TransportEndpoint> GetEndpoints()
        => HostIdentityAndCertProvider.DiscoverLocalEndpoints(_options.Value.Port);

    public async Task NotifyAndDisconnectRevokedDeviceAsync(string deviceId, CancellationToken ct = default)
    {
        foreach (var connId in _registry.MarkRevokedAndGetConnections(deviceId))
        {
            try
            {
                await _hubContext.Clients.Client(connId).OnDeviceRevoked("Device revoked by host.").ConfigureAwait(false);
            }
            catch
            {
                // Best-effort notification
            }
        }

        _registry.AbortConnections(deviceId);
    }
}
