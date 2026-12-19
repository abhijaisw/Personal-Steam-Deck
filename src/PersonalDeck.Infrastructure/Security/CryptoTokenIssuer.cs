using System.Security.Cryptography;
using System.Text;
using PersonalDeck.Application.Pairing;

namespace PersonalDeck.Infrastructure.Security;

public sealed class CryptoTokenIssuer : ITokenIssuer
{
    public (string PlaintextToken, string TokenHashSha256) IssueDeviceToken(string deviceId, string hostId)
    {
        var entropy = RandomNumberGenerator.GetBytes(32);
        var token = $"pd_{Convert.ToBase64String(entropy).Replace('+', '-').Replace('/', '_').TrimEnd('=')}";
        var hash = ComputeTokenHash(token);
        return (token, hash);
    }

    public string ComputeTokenHash(string plaintextToken)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(plaintextToken));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
