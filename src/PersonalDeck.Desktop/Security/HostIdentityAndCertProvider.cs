using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.ValueObjects;
using PersonalDeck.Infrastructure.Security;

namespace PersonalDeck.Desktop.Security;

[SupportedOSPlatform("windows")]
public sealed class HostIdentityAndCertProvider
{
    public string HostId { get; }
    public X509Certificate2 Certificate { get; }
    public string CertFingerprintSha256 { get; }

    private HostIdentityAndCertProvider(string hostId, X509Certificate2 certificate, string fingerprint)
    {
        HostId = hostId;
        Certificate = certificate;
        CertFingerprintSha256 = fingerprint;
    }

    public static HostIdentityAndCertProvider LoadOrCreate(string dataDirectory, string configuredHostId, string hostName)
    {
        Directory.CreateDirectory(dataDirectory);

        var hostId = ResolveHostId(dataDirectory, configuredHostId);
        var certPath = Path.Combine(dataDirectory, "server.pfx.dpapi");

        X509Certificate2 cert;
        if (File.Exists(certPath))
        {
            var protectedBytes = File.ReadAllBytes(certPath);
            var pfxBytes = DpapiSecretProtector.Unprotect(protectedBytes);
            cert = X509CertificateLoader.LoadPkcs12(pfxBytes, password: null, X509KeyStorageFlags.Exportable);
            if (cert.NotAfter <= DateTime.UtcNow.AddDays(30))
            {
                cert.Dispose();
                cert = CreateAndPersistCert(certPath, hostName);
            }
        }
        else
        {
            cert = CreateAndPersistCert(certPath, hostName);
        }

        var fingerprint = TlsCertificateManager.GetSha256Fingerprint(cert);
        return new HostIdentityAndCertProvider(hostId, cert, fingerprint);
    }

    /// <summary>The laptop's Bluetooth address ("AA:BB:CC:DD:EE:FF") while the RFCOMM service is advertising; otherwise null.</summary>
    public static string? AdvertisedBluetoothAddress { get; set; }

    public static IReadOnlyList<TransportEndpoint> DiscoverLocalEndpoints(int port)
    {
        var endpoints = new List<TransportEndpoint>
        {
            new(TransportKind.Usb, "127.0.0.1", port, Priority: 0)
        };

        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up ||
                    ni.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                {
                    continue;
                }

                var props = ni.GetIPProperties();
                foreach (var addr in props.UnicastAddresses)
                {
                    if (addr.Address.AddressFamily != AddressFamily.InterNetwork ||
                        IPAddress.IsLoopback(addr.Address))
                    {
                        continue;
                    }

                    var isVpn = ni.Description.Contains("Tailscale", StringComparison.OrdinalIgnoreCase) ||
                                ni.Description.Contains("WireGuard", StringComparison.OrdinalIgnoreCase) ||
                                ni.Name.Contains("Tailscale", StringComparison.OrdinalIgnoreCase) ||
                                ni.Name.Contains("WireGuard", StringComparison.OrdinalIgnoreCase) ||
                                ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel;

                    var kind = isVpn ? TransportKind.PrivateVpn : TransportKind.LanWifi;
                    endpoints.Add(new TransportEndpoint(kind, addr.Address.ToString(), port, Priority: isVpn ? 2 : 1));
                }
            }
        }
        catch
        {
            // Safe fallback to loopback if network enumeration fails
        }

        // Only set once the RFCOMM service is actually advertising, so phones never get a dead Bluetooth endpoint.
        if (AdvertisedBluetoothAddress is { } btAddress)
            endpoints.Add(new TransportEndpoint(TransportKind.Bluetooth, btAddress, 0, Priority: 3, BluetoothAddress: btAddress));

        return endpoints;
    }

    private static string ResolveHostId(string dataDirectory, string configuredHostId)
    {
        if (!string.IsNullOrWhiteSpace(configuredHostId))
            return configuredHostId;

        var idFile = Path.Combine(dataDirectory, "host.id");
        if (File.Exists(idFile))
        {
            var existing = File.ReadAllText(idFile).Trim();
            if (!string.IsNullOrWhiteSpace(existing))
                return existing;
        }

        var generated = $"win-{Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant()}";
        File.WriteAllText(idFile, generated);
        return generated;
    }

    private static X509Certificate2 CreateAndPersistCert(string certPath, string hostName)
    {
        var ips = DiscoverLocalEndpoints(5190)
            .Select(e => IPAddress.TryParse(e.Address, out var ip) ? ip : null)
            .Where(ip => ip is not null)!
            .Cast<IPAddress>()
            .ToArray();

        var cert = TlsCertificateManager.CreateSelfSignedServerCertificate(hostName, ips);
        var pfxBytes = cert.Export(X509ContentType.Pfx);
        var protectedBytes = DpapiSecretProtector.Protect(pfxBytes);
        File.WriteAllBytes(certPath, protectedBytes);
        return cert;
    }
}
