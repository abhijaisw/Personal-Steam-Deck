using System.Collections.Concurrent;

namespace PersonalDeck.Desktop.Hubs;

public sealed class HubConnectionRegistry
{
    private readonly ConcurrentDictionary<string, Dictionary<string, Action>> _deviceConnections = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> _revokedDevices = new(StringComparer.Ordinal);
    private readonly object _gate = new();

    public event Action? ConnectionsChanged;

    public int ConnectedDeviceCount => _deviceConnections.Count;

    public void Register(string deviceId, string connectionId, Action abortConnection)
    {
        _revokedDevices.TryRemove(deviceId, out _);

        lock (_gate)
        {
            if (!_deviceConnections.TryGetValue(deviceId, out var map))
            {
                map = new Dictionary<string, Action>(StringComparer.Ordinal);
                _deviceConnections[deviceId] = map;
            }

            map[connectionId] = abortConnection;
        }

        ConnectionsChanged?.Invoke();
    }

    public void Unregister(string deviceId, string connectionId)
    {
        lock (_gate)
        {
            if (_deviceConnections.TryGetValue(deviceId, out var map))
            {
                map.Remove(connectionId);
                if (map.Count == 0)
                    _deviceConnections.TryRemove(deviceId, out _);
            }
        }

        ConnectionsChanged?.Invoke();
    }

    public bool IsRevoked(string deviceId) => _revokedDevices.ContainsKey(deviceId);

    public IReadOnlyList<string> MarkRevokedAndGetConnections(string deviceId)
    {
        _revokedDevices[deviceId] = 0;

        lock (_gate)
        {
            return _deviceConnections.TryGetValue(deviceId, out var map)
                ? map.Keys.ToArray()
                : [];
        }
    }

    public void AbortConnections(string deviceId)
    {
        Action[] callbacks;
        lock (_gate)
        {
            if (!_deviceConnections.TryGetValue(deviceId, out var map))
                return;

            callbacks = map.Values.ToArray();
        }

        foreach (var abort in callbacks)
        {
            try { abort(); } catch { /* best effort */ }
        }
    }
}
