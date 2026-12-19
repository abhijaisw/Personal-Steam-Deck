namespace PersonalDeck.Application.Actions;

/// <summary>
/// Bounded O(1) ring buffer tracking recently processed CommandIds to prevent
/// duplicate execution on network retries without unbounded memory growth.
/// </summary>
public sealed class IdempotencyRingBuffer
{
    private readonly Guid[] _ring;
    private readonly HashSet<Guid> _lookup;
    private readonly object _gate = new();
    private int _cursor;

    public IdempotencyRingBuffer(int capacity = 256)
    {
        if (capacity <= 0)
            throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be positive.");

        _ring = new Guid[capacity];
        _lookup = new HashSet<Guid>(capacity);
    }

    public bool TryMarkSeen(Guid commandId)
    {
        if (commandId == Guid.Empty)
            return false;

        lock (_gate)
        {
            if (_lookup.Contains(commandId))
                return false;

            var evicted = _ring[_cursor];
            if (evicted != Guid.Empty)
                _lookup.Remove(evicted);

            _ring[_cursor] = commandId;
            _lookup.Add(commandId);
            _cursor = (_cursor + 1) % _ring.Length;
            return true;
        }
    }
}
