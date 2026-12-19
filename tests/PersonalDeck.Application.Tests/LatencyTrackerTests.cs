using PersonalDeck.Application.Telemetry;
using PersonalDeck.Contracts.Messages;

namespace PersonalDeck.Application.Tests;

public sealed class LatencyTrackerTests
{
    [Fact]
    public void GetPercentiles_ComputesAckCompletionAndExecutionP50P95P99()
    {
        var tracker = new LatencyTracker(100);
        for (int i = 1; i <= 100; i++)
        {
            tracker.Record(new LatencySampleDto(
                Guid.NewGuid(),
                AckLatencyMs: i * 0.5,
                CompletionLatencyMs: i * 1.0,
                ExecutionDurationMs: i * 0.25));
        }

        var p = tracker.GetPercentiles();
        Assert.Equal(100, p.SampleCount);
        Assert.Equal(25.0, p.AckP50Ms);
        Assert.Equal(47.5, p.AckP95Ms);
        Assert.Equal(49.5, p.AckP99Ms);
        Assert.Equal(50.0, p.CompletionP50Ms);
        Assert.Equal(95.0, p.CompletionP95Ms);
        Assert.Equal(99.0, p.CompletionP99Ms);
    }
}
