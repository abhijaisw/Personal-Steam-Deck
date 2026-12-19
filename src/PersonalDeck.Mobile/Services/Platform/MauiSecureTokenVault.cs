using System.Security.Cryptography;
using PersonalDeck.Mobile.Services.Security;

namespace PersonalDeck.Mobile.Services.Platform;

/// <summary>
/// Stores device tokens and identity keys in MAUI SecureStorage (backed by Android Keystore).
/// </summary>
public sealed class MauiSecureTokenVault : ISecureTokenVault
{
    private const string TokenPrefix = "pd_tok_";
    private const string DeviceIdKey = "pd_device_id";
    private const string PublicKeyKey = "pd_device_pk";

    public Task SaveTokenAsync(string hostId, string token, CancellationToken ct = default)
        => SecureStorage.Default.SetAsync(TokenPrefix + hostId, token);

    public Task<string?> GetTokenAsync(string hostId, CancellationToken ct = default)
        => SecureStorage.Default.GetAsync(TokenPrefix + hostId);

    public Task DeleteTokenAsync(string hostId, CancellationToken ct = default)
    {
        SecureStorage.Default.Remove(TokenPrefix + hostId);
        return Task.CompletedTask;
    }

    public async Task<(string DeviceId, string PublicKeyBase64)> GetOrCreateDeviceIdentityAsync(CancellationToken ct = default)
    {
        var deviceId = await SecureStorage.Default.GetAsync(DeviceIdKey).ConfigureAwait(false);
        var publicKey = await SecureStorage.Default.GetAsync(PublicKeyKey).ConfigureAwait(false);

        if (!string.IsNullOrWhiteSpace(deviceId) && !string.IsNullOrWhiteSpace(publicKey))
            return (deviceId, publicKey);

        deviceId = $"and-{Guid.NewGuid():N}";
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        publicKey = Convert.ToBase64String(ecdsa.ExportSubjectPublicKeyInfo());

        await SecureStorage.Default.SetAsync(DeviceIdKey, deviceId).ConfigureAwait(false);
        await SecureStorage.Default.SetAsync(PublicKeyKey, publicKey).ConfigureAwait(false);
        return (deviceId, publicKey);
    }
}
