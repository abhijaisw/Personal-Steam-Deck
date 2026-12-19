using System.Security.Cryptography.X509Certificates;
using PersonalDeck.Infrastructure.Security;

namespace PersonalDeck.Mobile.Services.Security;

public static class PinnedTlsHandlerFactory
{
    public static HttpMessageHandler CreatePinnedHandler(string expectedCertFingerprintSha256)
    {
        return new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (_, cert, _, _) =>
            {
                if (cert is null)
                    return false;

                var x509 = cert as X509Certificate2 ?? new X509Certificate2(cert);
                return TlsCertificateManager.VerifyPinnedFingerprint(x509, expectedCertFingerprintSha256);
            }
        };
    }
}
