namespace PersonalDeck.Mobile.Services.Security;

public interface ISecureTokenVault
{
    Task SaveTokenAsync(string hostId, string token, CancellationToken ct = default);
    Task<string?> GetTokenAsync(string hostId, CancellationToken ct = default);
    Task DeleteTokenAsync(string hostId, CancellationToken ct = default);
    Task<(string DeviceId, string PublicKeyBase64)> GetOrCreateDeviceIdentityAsync(CancellationToken ct = default);
}
