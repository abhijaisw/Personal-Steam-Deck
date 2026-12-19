using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using PersonalDeck.Application.Pairing;
using PersonalDeck.Application.Telemetry;
using PersonalDeck.Contracts.Hubs;
using PersonalDeck.Contracts.Messages;
using PersonalDeck.Contracts.Pairing;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.ValueObjects;
using PersonalDeck.Desktop.Security;
using Xunit.Abstractions;

namespace PersonalDeck.Desktop.IntegrationTests;

public sealed class LatencyAndResourceBenchmarkTests : IClassFixture<DesktopHostFactory>
{
    private readonly DesktopHostFactory _factory;
    private readonly ITestOutputHelper _output;

    public LatencyAndResourceBenchmarkTests(DesktopHostFactory factory, ITestOutputHelper output)
    {
        _factory = factory;
        _output = output;
    }

    [Fact]
    public async Task Measure_SignalRAck_And_ActualActionCompletion_P50P95P99()
    {
        using var scope = _factory.Services.CreateScope();
        var orchestrator = scope.ServiceProvider.GetRequiredService<PairingOrchestrator>();
        var identity = scope.ServiceProvider.GetRequiredService<HostIdentityAndCertProvider>();

        var qr = orchestrator.CreatePairingSession(
            identity.HostId,
            "BenchLaptop",
            identity.CertFingerprintSha256,
            [new TransportEndpoint(TransportKind.LanWifi, "127.0.0.1", 5190, 1)]);

        using var http = _factory.CreateClient();
        var resp = await http.PostAsJsonAsync("/api/pairing/complete",
            new PairingHandshakeRequest("bench-phone", "Bench Phone", "pk", qr.PairingNonce));
        var handshake = await resp.Content.ReadFromJsonAsync<PairingHandshakeResponse>();
        var token = handshake!.DeviceToken!;

        var pending = new ConcurrentDictionary<Guid, (long SentTs, TaskCompletionSource<long> Done)>();

        await using var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, DeckProtocolConstants.HubRoute), opts =>
            {
                opts.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                opts.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .AddMessagePackProtocol()
            .Build();

        hub.On<ActionResultEvent>(nameof(IPersonalDeckClient.OnActionCompleted), evt =>
        {
            if (pending.TryRemove(evt.CommandId, out var entry))
                entry.Done.TrySetResult(Stopwatch.GetTimestamp());
        });

        await hub.StartAsync();

        // Warmup 5 calls
        for (int w = 0; w < 5; w++)
        {
            var wid = Guid.NewGuid();
            var wtcs = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
            pending[wid] = (Stopwatch.GetTimestamp(), wtcs);
            await hub.InvokeAsync<ExecuteButtonAck>(nameof(IPersonalDeckHub.ExecuteButtonAsync),
                new ExecuteButtonRequest(wid, $"w-{w}", "teams.mute", DateTimeOffset.UtcNow.UtcTicks));
            await wtcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }

        const int sampleCount = 100;
        var ackTimes = new List<double>(sampleCount);
        var completionTimes = new List<double>(sampleCount);

        var totalSw = Stopwatch.StartNew();
        for (int i = 0; i < sampleCount; i++)
        {
            var id = Guid.NewGuid();
            var tcs = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
            var t0 = Stopwatch.GetTimestamp();
            pending[id] = (t0, tcs);

            var ack = await hub.InvokeAsync<ExecuteButtonAck>(nameof(IPersonalDeckHub.ExecuteButtonAsync),
                new ExecuteButtonRequest(id, $"btn-{i}", "teams.mute", DateTimeOffset.UtcNow.UtcTicks));
            var tAck = Stopwatch.GetTimestamp();

            Assert.True(ack.Accepted);
            var tDone = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

            ackTimes.Add(Stopwatch.GetElapsedTime(t0, tAck).TotalMilliseconds);
            completionTimes.Add(Stopwatch.GetElapsedTime(t0, tDone).TotalMilliseconds);
        }
        totalSw.Stop();

        ackTimes.Sort();
        completionTimes.Sort();

        static double Pct(List<double> sorted, double p)
            => sorted[Math.Clamp((int)Math.Ceiling(p * sorted.Count) - 1, 0, sorted.Count - 1)];

        var proc = Process.GetCurrentProcess();
        var ramMb = proc.WorkingSet64 / (1024.0 * 1024.0);
        var throughput = sampleCount / totalSw.Elapsed.TotalSeconds;

        _output.WriteLine($"Samples: {sampleCount}, Throughput: {throughput:F1} cmd/s, WorkingSet: {ramMb:F1} MB");
        _output.WriteLine($"SignalR Ack (ms):        P50={Pct(ackTimes, 0.50):F3}, P95={Pct(ackTimes, 0.95):F3}, P99={Pct(ackTimes, 0.99):F3}");
        _output.WriteLine($"Action Completion (ms):  P50={Pct(completionTimes, 0.50):F3}, P95={Pct(completionTimes, 0.95):F3}, P99={Pct(completionTimes, 0.99):F3}");

        Assert.True(Pct(completionTimes, 0.95) < 100.0, $"Expected P95 completion < 100ms, got {Pct(completionTimes, 0.95):F2}ms");
    }
}
