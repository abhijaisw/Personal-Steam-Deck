using System.Text;
using Microsoft.Extensions.Options;
using PersonalDeck.Contracts.Messages;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Desktop.Configuration;
using PersonalDeck.Desktop.Executors;
using PersonalDeck.Desktop.Pipeline;
using PersonalDeck.Desktop.Security;

namespace PersonalDeck.Desktop.IntegrationTests;

public sealed class DesktopUnitAndSecurityTests
{
    [Theory]
    [InlineData("Ctrl+Shift+M", 2)]
    [InlineData("Win+Shift+S", 2)]
    [InlineData("F5", 0)]
    [InlineData("Space", 0)]
    public void KeyboardShortcutParser_ValidSpecs_ParseCorrectly(string spec, int expectedModifiers)
    {
        var ok = KeyboardShortcutParser.TryParse(spec, out var parsed, out var error);

        Assert.True(ok, error);
        Assert.NotNull(parsed);
        Assert.Equal(expectedModifiers, parsed.Modifiers.Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ctrl+Shift")]
    [InlineData("M+Ctrl")]
    [InlineData("Ctrl+UNKNOWNKEY")]
    public void KeyboardShortcutParser_InvalidSpecs_AreRejected(string spec)
    {
        var ok = KeyboardShortcutParser.TryParse(spec, out _, out var error);

        Assert.False(ok);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Theory]
    [InlineData(@"C:\Tools\..\Windows\System32\cmd.exe")]
    [InlineData(@"relative\app.exe")]
    [InlineData("")]
    public void AppLaunchExecutor_PathTraversalAndRelativePaths_AreRejected(string path)
    {
        var err = AppLaunchExecutor.ValidatePath(path, null);
        Assert.NotNull(err);
    }

    [Fact]
    public async Task AllowlistedScriptExecutor_EnforcesSha256IntegrityAndExecutesValidBatch()
    {
        var scriptPath = Path.Combine(Path.GetTempPath(), $"pd_test_{Guid.NewGuid():N}.cmd");
        try
        {
            await File.WriteAllTextAsync(scriptPath, "@echo off\r\nexit /b 0\r\n", Encoding.ASCII);
            var validHash = await AllowlistedScriptExecutor.ComputeFileSha256Async(scriptPath);

            var executor = new AllowlistedScriptExecutor();

            // Tampered hash must be rejected
            var badEntry = new AllowlistEntry("test.script", "Test", ActionKind.RunAllowlistedScript, scriptPath, ExpectedSha256: new string('0', 64));
            var badResult = await executor.ExecuteAsync(badEntry, null);
            Assert.Equal(ExecutionStatus.RejectedNotAllowlisted, badResult.Status);

            // Valid hash must succeed
            var goodEntry = badEntry with { ExpectedSha256 = validHash };
            var goodResult = await executor.ExecuteAsync(goodEntry, null);
            Assert.Equal(ExecutionStatus.Succeeded, goodResult.Status);
        }
        finally
        {
            if (File.Exists(scriptPath))
                File.Delete(scriptPath);
        }
    }

    [Fact]
    public async Task AllowlistedScriptExecutor_ScriptWithLargeOutput_CompletesInsteadOfHanging()
    {
        var scriptPath = Path.Combine(Path.GetTempPath(), $"pd_test_{Guid.NewGuid():N}.cmd");
        try
        {
            // ~100 KB of output: far more than an OS pipe buffer holds.
            await File.WriteAllTextAsync(scriptPath,
                "@echo off\r\nfor /L %%i in (1,1,2000) do echo line %%i xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx\r\nexit /b 0\r\n",
                Encoding.ASCII);
            var entry = new AllowlistEntry("test.noisy", "Noisy", ActionKind.RunAllowlistedScript, scriptPath,
                ExpectedSha256: await AllowlistedScriptExecutor.ComputeFileSha256Async(scriptPath));

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var result = await new AllowlistedScriptExecutor().ExecuteAsync(entry, null, cts.Token);

            Assert.Equal(ExecutionStatus.Succeeded, result.Status);
        }
        finally
        {
            if (File.Exists(scriptPath))
                File.Delete(scriptPath);
        }
    }

    [Fact]
    public async Task LanDiscoveryBeacon_KeepsAnsweringAfterAProbeClientDisappears()
    {
        var dataDir = Path.Combine(Path.GetTempPath(), $"pd_beacon_{Guid.NewGuid():N}");
        int port;
        using (var probePort = new System.Net.Sockets.UdpClient(0))
            port = ((System.Net.IPEndPoint)probePort.Client.LocalEndPoint!).Port;

        var options = Options.Create(new DesktopAgentOptions { DiscoveryBeaconPort = port, EnableLanDiscovery = true, HostName = "BeaconTest" });
        var identity = HostIdentityAndCertProvider.LoadOrCreate(dataDir, "", "BeaconTest");
        using var beacon = new PersonalDeck.Desktop.Discovery.LanDiscoveryBeaconService(
            options, identity, Microsoft.Extensions.Logging.Abstractions.NullLogger<PersonalDeck.Desktop.Discovery.LanDiscoveryBeaconService>.Instance);
        await beacon.StartAsync(CancellationToken.None);
        try
        {
            var target = new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, port);
            var probe = Encoding.UTF8.GetBytes("PERSONALDECK_DISCOVER_V1");

            // Clients that flood probes and close at once: replies to the queued probes hit a closed port,
            // and Windows reports the ICMP "port unreachable" as a connection reset on the beacon's next receive.
            // Several rounds, because each single round only sometimes loses the race.
            for (var round = 0; round < 10; round++)
            {
                using (var gone = new System.Net.Sockets.UdpClient(0))
                {
                    for (var i = 0; i < 2000; i++)
                        gone.Send(probe, probe.Length, target);
                }
                await Task.Delay(50);
            }
            await Task.Delay(300);

            using var client = new System.Net.Sockets.UdpClient(0);
            await client.SendAsync(probe, probe.Length, target);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            var reply = await client.ReceiveAsync(cts.Token);

            Assert.Contains("BeaconTest", Encoding.UTF8.GetString(reply.Buffer));
        }
        finally
        {
            await beacon.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public void ActionExecutionChannel_EnforcesBoundedBackpressure()
    {
        var opts = Options.Create(new DesktopAgentOptions { QueueCapacity = 8 });
        var channel = new ActionExecutionChannel(opts);

        for (int i = 0; i < 8; i++)
        {
            var item = new QueuedActionWorkItem(
                new ExecuteButtonRequest(Guid.NewGuid(), "b1", "a1", 0),
                "conn1", "dev1", 0, 1.0);
            Assert.True(channel.TryEnqueue(item));
        }

        // 9th item must be rejected immediately due to bounded capacity
        var overflow = new QueuedActionWorkItem(
            new ExecuteButtonRequest(Guid.NewGuid(), "b1", "a1", 0),
            "conn1", "dev1", 0, 1.0);
        Assert.False(channel.TryEnqueue(overflow));
    }

    [Fact]
    public void DpapiSecretProtector_RoundTripsBytes()
    {
        var secret = "super-secret-tls-key-material"u8.ToArray();
        var protectedBytes = DpapiSecretProtector.Protect(secret);
        Assert.NotEqual(secret, protectedBytes);

        var unprotected = DpapiSecretProtector.Unprotect(protectedBytes);
        Assert.Equal(secret, unprotected);
    }
}
