using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.ValueObjects;

namespace PersonalDeck.Core.Interfaces;

public interface IClock
{
    DateTimeOffset UtcNow { get; }
    long UtcTicks { get; }
}

public interface IProfileRepository
{
    Task<IReadOnlyList<DeckProfile>> GetAllAsync(CancellationToken ct = default);
    Task<DeckProfile?> GetByIdAsync(string profileId, CancellationToken ct = default);
    Task UpsertAsync(DeckProfile profile, CancellationToken ct = default);
    Task DeleteAsync(string profileId, CancellationToken ct = default);
    Task<(long Version, string ETag)> GetBundleVersionAsync(CancellationToken ct = default);
}

public interface IActionRepository
{
    Task<IReadOnlyList<DeckAction>> GetAllAsync(CancellationToken ct = default);
    Task<DeckAction?> GetByIdAsync(string actionId, CancellationToken ct = default);
    Task UpsertAsync(DeckAction action, CancellationToken ct = default);
    Task DeleteAsync(string actionId, CancellationToken ct = default);
}

public interface IAllowlistRepository
{
    Task<IReadOnlyList<AllowlistEntry>> GetAllAsync(CancellationToken ct = default);
    Task<AllowlistEntry?> GetByActionIdAsync(string actionId, CancellationToken ct = default);
    Task UpsertAsync(AllowlistEntry entry, CancellationToken ct = default);
    Task DeleteAsync(string actionId, CancellationToken ct = default);
}

public interface IDeviceStore
{
    Task<IReadOnlyList<PairedDevice>> GetPairedDevicesAsync(CancellationToken ct = default);
    Task<PairedDevice?> GetPairedDeviceAsync(string deviceId, CancellationToken ct = default);
    Task<PairedDevice?> FindByTokenHashAsync(string tokenHashSha256, CancellationToken ct = default);
    Task UpsertPairedDeviceAsync(PairedDevice device, CancellationToken ct = default);
    Task RevokeDeviceAsync(string deviceId, CancellationToken ct = default);

    Task<IReadOnlyList<LaptopHost>> GetHostsAsync(CancellationToken ct = default);
    Task<LaptopHost?> GetHostAsync(string hostId, CancellationToken ct = default);
    Task UpsertHostAsync(LaptopHost host, CancellationToken ct = default);
    Task RemoveHostAsync(string hostId, CancellationToken ct = default);
}

public sealed record ActionExecutionResult(
    ExecutionStatus Status,
    double DurationMs,
    string? Message = null);

public interface IActionExecutor
{
    bool CanExecute(ActionKind kind);
    Task<ActionExecutionResult> ExecuteAsync(
        AllowlistEntry allowlistEntry,
        DeckAction? action,
        CancellationToken ct = default);
}

/// <summary>
/// Platform-agnostic transport channel abstraction supporting USB, Wi-Fi LAN,
/// Bluetooth, Hybrid Wi-Fi + Bluetooth, and Private VPN transports.
/// </summary>
public interface ITransportChannel : IAsyncDisposable
{
    TransportKind Kind { get; }
    ConnectionState State { get; }
    TransportEndpoint? ActiveEndpoint { get; }
    bool SupportsLowLatencyStreaming { get; }
    Task ConnectAsync(TransportEndpoint endpoint, string? certFingerprintSha256, CancellationToken ct = default);
    Task DisconnectAsync(CancellationToken ct = default);
}

public interface ITransportSelector
{
    IReadOnlyList<TransportEndpoint> OrderEndpoints(
        IReadOnlyList<TransportEndpoint> endpoints,
        TransportKind? preferred = null);
}
