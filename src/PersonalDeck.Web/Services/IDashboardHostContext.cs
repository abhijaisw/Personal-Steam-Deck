using PersonalDeck.Core.ValueObjects;

namespace PersonalDeck.Web.Services;

public interface IDashboardHostContext
{
    string HostId { get; }
    string HostName { get; }
    int Port { get; }
    string CertFingerprintSha256 { get; }
    int ConnectedDeviceCount { get; }
    bool IsEmbeddedDesktopAgent { get; }
    IReadOnlyList<TransportEndpoint> GetEndpoints();
    Task NotifyAndDisconnectRevokedDeviceAsync(string deviceId, CancellationToken ct = default);
}
