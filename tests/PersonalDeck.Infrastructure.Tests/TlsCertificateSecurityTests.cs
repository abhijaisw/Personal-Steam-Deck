using System.Net;
using PersonalDeck.Infrastructure.Security;

namespace PersonalDeck.Infrastructure.Tests;

public sealed class TlsCertificateSecurityTests
{
    [Fact]
    public void SelfSignedCertificate_PinningMatchesValidAndRejectsTamperedFingerprint()
    {
        using var cert = TlsCertificateManager.CreateSelfSignedServerCertificate(
            "office-laptop",
            [IPAddress.Parse("192.168.1.50")]);

        var fp = TlsCertificateManager.GetSha256Fingerprint(cert);

        Assert.Equal(64, fp.Length);
        Assert.True(TlsCertificateManager.VerifyPinnedFingerprint(cert, fp));
        Assert.False(TlsCertificateManager.VerifyPinnedFingerprint(cert, new string('0', 64)));
        Assert.False(TlsCertificateManager.VerifyPinnedFingerprint(null, fp));
    }
}
