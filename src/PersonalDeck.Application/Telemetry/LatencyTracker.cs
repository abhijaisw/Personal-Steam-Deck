using PersonalDeck.Contracts.Messages;

namespace PersonalDeck.Application.Telemetry;

public sealed record LatencyPercentiles(
    int SampleCount,
    double AckP50Ms,
    double AckP95Ms,
    double AckP99Ms,
    double CompletionP50Ms,
    double CompletionP95Ms,
    double CompletionP99Ms,
    double ExecutionP50Ms,
    double ExecutionP95Ms,
    double ExecutionP99Ms);

/// <summary>
/// Bounded ring-buffer telemetry tracker measuring P50/P95/P99 for both hub
/// acknowledgement and actual end-to-end action completion latency.
/// </summary>
public sealed class LatencyTracker
{
    private readonly LatencySampleDto[] _samples;
    private readonly object _gate = new();
    private int _count;
    private int _cursor;

    public LatencyTracker(int capacity = 1024)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);

        _samples = new LatencySampleDto[capacity];
    }

    public void Record(LatencySampleDto sample)
    {
        lock (_gate)
        {
            _samples[_cursor] = sample;
            _cursor = (_cursor + 1) % _samples.Length;
            if (_count < _samples.Length)
                _count++;
        }
    }

    public LatencyPercentiles GetPercentiles()
    {
        LatencySampleDto[] snapshot;
        lock (_gate)
        {
            if (_count == 0)
                return new LatencyPercentiles(0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

            snapshot = new LatencySampleDto[_count];
            Array.Copy(_samples, snapshot, _count);
        }

        var ack = snapshot.Select(s => s.AckLatencyMs).OrderBy(v => v).ToArray();
        var comp = snapshot.Select(s => s.CompletionLatencyMs).OrderBy(v => v).ToArray();
        var exec = snapshot.Select(s => s.ExecutionDurationMs).OrderBy(v => v).ToArray();

        return new LatencyPercentiles(
            snapshot.Length,
            Percentile(ack, 0.50),
            Percentile(ack, 0.95),
            Percentile(ack, 0.99),
            Percentile(comp, 0.50),
            Percentile(comp, 0.95),
            Percentile(comp, 0.99),
            Percentile(exec, 0.50),
            Percentile(exec, 0.95),
            Percentile(exec, 0.99));
    }

    private static double Percentile(double[] sorted, double p)
    {
        if (sorted.Length == 0)
            return 0;

        var index = (int)Math.Ceiling(p * sorted.Length) - 1;
        index = Math.Clamp(index, 0, sorted.Length - 1);
        return sorted[index];
    }
}
