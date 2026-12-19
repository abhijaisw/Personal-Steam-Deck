using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using PersonalDeck.Application.Pairing;
using PersonalDeck.Contracts.Hubs;
using PersonalDeck.Contracts.Messages;
using PersonalDeck.Contracts.Pairing;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.ValueObjects;
using PersonalDeck.Desktop.Security;

namespace PersonalDeck.Desktop.IntegrationTests;

public sealed class DesktopIntegrationAndSecurityTests : IClassFixture<DesktopHostFactory>
{
    private readonly DesktopHostFactory _factory;

    public DesktopIntegrationAndSecurityTests(DesktopHostFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Health_IsPublic_WhileProtectedEndpointsRequireAuth()
    {
        using var client = _factory.CreateClient();

        var health = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);

        var status = await client.GetAsync("/api/host/status");
        Assert.Equal(HttpStatusCode.Unauthorized, status.StatusCode);
    }

    [Fact]
    public async Task SignalR_PairingExecutionDuplicateAndRevocation_WorkEndToEnd()
    {
        var token = await PairTestDeviceAsync("pixel-int-1", "Pixel Test");

        var completionTcs = new TaskCompletionSource<ActionResultEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        var revokedTcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

        await using var hub = CreateHubConnection(token);
        hub.On<ActionResultEvent>(nameof(IPersonalDeckClient.OnActionCompleted), evt => completionTcs.TrySetResult(evt));
        hub.On<string>(nameof(IPersonalDeckClient.OnDeviceRevoked), reason => revokedTcs.TrySetResult(reason));

        await hub.StartAsync();

        // 1. Valid allowlisted command
        var cmdId = Guid.NewGuid();
        var req = new ExecuteButtonRequest(cmdId, "btn-mute", "teams.mute", DateTimeOffset.UtcNow.UtcTicks);
        var ack = await hub.InvokeAsync<ExecuteButtonAck>(nameof(IPersonalDeckHub.ExecuteButtonAsync), req);

        Assert.True(ack.Accepted);
        var completed = await completionTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(cmdId, completed.CommandId);
        Assert.Equal((int)ExecutionStatus.Succeeded, completed.StatusCode);

        // 2. Duplicate CommandId must be rejected
        var dupAck = await hub.InvokeAsync<ExecuteButtonAck>(nameof(IPersonalDeckHub.ExecuteButtonAsync), req);
        Assert.False(dupAck.Accepted);
        Assert.Equal((int)ExecutionStatus.DuplicateIgnored, dupAck.StatusCode);

        // 3. Unknown ActionId must be rejected
        var badReq = new ExecuteButtonRequest(Guid.NewGuid(), "btn-bad", "shell.rm_rf", DateTimeOffset.UtcNow.UtcTicks);
        var badAck = await hub.InvokeAsync<ExecuteButtonAck>(nameof(IPersonalDeckHub.ExecuteButtonAsync), badReq);
        Assert.False(badAck.Accepted);
        Assert.Equal((int)ExecutionStatus.RejectedNotAllowlisted, badAck.StatusCode);

        // 4. Revoke device -> client is notified & disconnected, and reconnect fails
        using var apiClient = _factory.CreateClient();
        apiClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var revokeResp = await apiClient.PostAsync("/api/devices/pixel-int-1/revoke", content: null);
        Assert.Equal(HttpStatusCode.OK, revokeResp.StatusCode);

        var revokeReason = await revokedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Contains("revoked", revokeReason, StringComparison.OrdinalIgnoreCase);

        await using var revokedHub = CreateHubConnection(token);
        await Assert.ThrowsAnyAsync<Exception>(() => revokedHub.StartAsync());
    }

    private async Task<string> PairTestDeviceAsync(string deviceId, string deviceName)
    {
        using var scope = _factory.Services.CreateScope();
        var orchestrator = scope.ServiceProvider.GetRequiredService<PairingOrchestrator>();
        var identity = scope.ServiceProvider.GetRequiredService<HostIdentityAndCertProvider>();

        var qr = orchestrator.CreatePairingSession(
            identity.HostId,
            "TestLaptop",
            identity.CertFingerprintSha256,
            [new TransportEndpoint(TransportKind.LanWifi, "127.0.0.1", 5190, 1)]);

        using var client = _factory.CreateClient();
        var resp = await client.PostAsJsonAsync("/api/pairing/complete",
            new PairingHandshakeRequest(deviceId, deviceName, "pk-test", qr.PairingNonce));
        resp.EnsureSuccessStatusCode();

        var handshake = await resp.Content.ReadFromJsonAsync<PairingHandshakeResponse>();
        Assert.NotNull(handshake);
        Assert.True(handshake.Success);
        return handshake.DeviceToken!;
    }

    private HubConnection CreateHubConnection(string token)
    {
        return new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, DeckProtocolConstants.HubRoute), opts =>
            {
                opts.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                opts.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .AddMessagePackProtocol()
            .Build();
    }
}
