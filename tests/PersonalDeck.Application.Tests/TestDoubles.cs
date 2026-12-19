using PersonalDeck.Application.Pairing;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.Interfaces;

namespace PersonalDeck.Application.Tests;

internal sealed class FakeClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
    public long UtcTicks => UtcNow.UtcTicks;
}

internal sealed class InMemoryAllowlistRepository : IAllowlistRepository
{
    private readonly Dictionary<string, AllowlistEntry> _entries = new(StringComparer.Ordinal);

    public Task<IReadOnlyList<AllowlistEntry>> GetAllAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<AllowlistEntry>>(_entries.Values.ToArray());

    public Task<AllowlistEntry?> GetByActionIdAsync(string actionId, CancellationToken ct = default)
        => Task.FromResult(_entries.TryGetValue(actionId, out var entry) ? entry : null);

    public Task UpsertAsync(AllowlistEntry entry, CancellationToken ct = default)
    {
        _entries[entry.ActionId] = entry;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string actionId, CancellationToken ct = default)
    {
        _entries.Remove(actionId);
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryActionRepository : IActionRepository
{
    private readonly Dictionary<string, DeckAction> _actions = new(StringComparer.Ordinal);

    public Task<IReadOnlyList<DeckAction>> GetAllAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<DeckAction>>(_actions.Values.ToArray());

    public Task<DeckAction?> GetByIdAsync(string actionId, CancellationToken ct = default)
        => Task.FromResult(_actions.TryGetValue(actionId, out var action) ? action : null);

    public Task UpsertAsync(DeckAction action, CancellationToken ct = default)
    {
        _actions[action.ActionId] = action;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string actionId, CancellationToken ct = default)
    {
        _actions.Remove(actionId);
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryDeviceStore : IDeviceStore
{
    private readonly Dictionary<string, PairedDevice> _devices = new(StringComparer.Ordinal);
    private readonly Dictionary<string, LaptopHost> _hosts = new(StringComparer.Ordinal);

    public Task<IReadOnlyList<PairedDevice>> GetPairedDevicesAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<PairedDevice>>(_devices.Values.ToArray());

    public Task<PairedDevice?> GetPairedDeviceAsync(string deviceId, CancellationToken ct = default)
        => Task.FromResult(_devices.TryGetValue(deviceId, out var d) ? d : null);

    public Task<PairedDevice?> FindByTokenHashAsync(string tokenHashSha256, CancellationToken ct = default)
        => Task.FromResult(_devices.Values.FirstOrDefault(d => !d.IsRevoked && d.TokenHashSha256 == tokenHashSha256));

    public Task UpsertPairedDeviceAsync(PairedDevice device, CancellationToken ct = default)
    {
        _devices[device.DeviceId] = device;
        return Task.CompletedTask;
    }

    public Task RevokeDeviceAsync(string deviceId, CancellationToken ct = default)
    {
        if (_devices.TryGetValue(deviceId, out var d))
            _devices[deviceId] = d with { IsRevoked = true };
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<LaptopHost>> GetHostsAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<LaptopHost>>(_hosts.Values.ToArray());

    public Task<LaptopHost?> GetHostAsync(string hostId, CancellationToken ct = default)
        => Task.FromResult(_hosts.TryGetValue(hostId, out var h) ? h : null);

    public Task UpsertHostAsync(LaptopHost host, CancellationToken ct = default)
    {
        _hosts[host.HostId] = host;
        return Task.CompletedTask;
    }

    public Task RemoveHostAsync(string hostId, CancellationToken ct = default)
    {
        _hosts.Remove(hostId);
        return Task.CompletedTask;
    }
}

internal sealed class FakeTokenIssuer : ITokenIssuer
{
    public (string PlaintextToken, string TokenHashSha256) IssueDeviceToken(string deviceId, string hostId)
        => ($"tok_{deviceId}_{hostId}", $"hash_{deviceId}_{hostId}");

    public string ComputeTokenHash(string plaintextToken) => $"hash_{plaintextToken}";
}

internal sealed class RecordingExecutor : IActionExecutor
{
    public int ExecutionCount { get; private set; }
    public bool CanExecute(ActionKind kind) => true;

    public Task<ActionExecutionResult> ExecuteAsync(
        AllowlistEntry allowlistEntry,
        DeckAction? action,
        CancellationToken ct = default)
    {
        ExecutionCount++;
        return Task.FromResult(new ActionExecutionResult(ExecutionStatus.Succeeded, 1.5, "OK"));
    }
}
