using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace PersonalDeck.Desktop.Security;

/// <summary>
/// Protects host-local secrets (such as the TLS private key) at rest using Windows DPAPI.
/// </summary>
[SupportedOSPlatform("windows")]
public static class DpapiSecretProtector
{
    private static readonly byte[] Entropy = "PersonalDeck.Desktop.Secret.v1"u8.ToArray();

    public static byte[] Protect(byte[] plaintext)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        return ProtectedData.Protect(plaintext, Entropy, DataProtectionScope.CurrentUser);
    }

    public static byte[] Unprotect(byte[] protectedBytes)
    {
        ArgumentNullException.ThrowIfNull(protectedBytes);
        return ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.CurrentUser);
    }
}
