using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace PersonalDeck.Infrastructure.Security;

public static class TlsCertificateManager
{
    public static X509Certificate2 CreateSelfSignedServerCertificate(
        string hostName,
        IEnumerable<IPAddress>? extraSanIps = null,
        TimeSpan? validity = null)
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var subject = new X500DistinguishedName($"CN=PersonalDeck-{hostName}");
        var request = new CertificateRequest(subject, ecdsa, HashAlgorithmName.SHA256);

        request.CertificateExtensions.Add(
            new X509BasicConstraintsExtension(false, false, 0, false));
        request.CertificateExtensions.Add(
            new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, false));
        request.CertificateExtensions.Add(
            new X509EnhancedKeyUsageExtension(
                new OidCollection { new("1.3.6.1.5.5.7.3.1") }, // Server Authentication
                false));

        var sanBuilder = new SubjectAlternativeNameBuilder();
        sanBuilder.AddDnsName("localhost");
        sanBuilder.AddDnsName(hostName);
        sanBuilder.AddIpAddress(IPAddress.Loopback);
        sanBuilder.AddIpAddress(IPAddress.IPv6Loopback);

        if (extraSanIps is not null)
        {
            foreach (var ip in extraSanIps)
            {
                sanBuilder.AddIpAddress(ip);
            }
        }

        request.CertificateExtensions.Add(sanBuilder.Build());

        var now = DateTimeOffset.UtcNow;
        var cert = request.CreateSelfSigned(
            now.AddMinutes(-5),
            now.Add(validity ?? TimeSpan.FromDays(365 * 2)));

        return cert;
    }

    public static string GetSha256Fingerprint(X509Certificate2 certificate)
    {
        var hash = certificate.GetCertHash(HashAlgorithmName.SHA256);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static bool VerifyPinnedFingerprint(X509Certificate2? certificate, string expectedSha256)
    {
        if (certificate is null || string.IsNullOrWhiteSpace(expectedSha256))
            return false;

        var actual = GetSha256Fingerprint(certificate);
        return CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.ASCII.GetBytes(actual),
            System.Text.Encoding.ASCII.GetBytes(expectedSha256.Trim().ToLowerInvariant()));
    }
}
