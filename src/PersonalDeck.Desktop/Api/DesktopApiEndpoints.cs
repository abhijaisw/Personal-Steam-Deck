using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using PersonalDeck.Application.Pairing;
using PersonalDeck.Application.Profiles;
using PersonalDeck.Application.Telemetry;
using PersonalDeck.Contracts.Hubs;
using PersonalDeck.Contracts.Pairing;
using PersonalDeck.Contracts.Profiles;
using PersonalDeck.Core.Interfaces;
using PersonalDeck.Desktop.Configuration;
using PersonalDeck.Desktop.Hubs;
using PersonalDeck.Desktop.Security;

namespace PersonalDeck.Desktop.Api;

public static class DesktopApiEndpoints
{
    public static IEndpointRouteBuilder MapDesktopApiEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/health", () => Results.Ok(new { status = "healthy" }))
           .AllowAnonymous();

        app.MapPost("/api/pairing/complete", async (
            PairingHandshakeRequest request,
            PairingOrchestrator orchestrator,
            HostIdentityAndCertProvider identity,
            IOptions<DesktopAgentOptions> options,
            CancellationToken ct) =>
        {
            var result = await orchestrator.CompletePairingAsync(
                request,
                identity.HostId,
                options.Value.HostName,
                ct).ConfigureAwait(false);

            return result.Success ? Results.Ok(result) : Results.BadRequest(result);
        }).AllowAnonymous();

        var api = app.MapGroup("/api").RequireAuthorization();

        api.MapGet("/host/status", async (
            HostIdentityAndCertProvider identity,
            IOptions<DesktopAgentOptions> options,
            IProfileRepository profiles,
            HubConnectionRegistry registry,
            LatencyTracker latency,
            CancellationToken ct) =>
        {
            var (version, etag) = await profiles.GetBundleVersionAsync(ct).ConfigureAwait(false);
            return Results.Ok(new
            {
                identity.HostId,
                options.Value.HostName,
                options.Value.Port,
                identity.CertFingerprintSha256,
                ConnectedDevices = registry.ConnectedDeviceCount,
                ConfigVersion = version,
                ConfigETag = etag,
                Latency = latency.GetPercentiles()
            });
        });

        api.MapPost("/pairing/session", (
            PairingOrchestrator orchestrator,
            HostIdentityAndCertProvider identity,
            IOptions<DesktopAgentOptions> options) =>
        {
            var endpoints = HostIdentityAndCertProvider.DiscoverLocalEndpoints(options.Value.Port);
            var payload = orchestrator.CreatePairingSession(
                identity.HostId,
                options.Value.HostName,
                identity.CertFingerprintSha256,
                endpoints);
            return Results.Ok(payload);
        });

        api.MapGet("/devices", async (IDeviceStore deviceStore, CancellationToken ct) =>
        {
            var devices = await deviceStore.GetPairedDevicesAsync(ct).ConfigureAwait(false);
            return Results.Ok(devices.Select(d => new
            {
                d.DeviceId,
                d.DeviceName,
                d.PairedUtc,
                d.LastSeenUtc,
                d.IsRevoked
            }));
        });

        api.MapPost("/devices/{deviceId}/revoke", async (
            string deviceId,
            IDeviceStore deviceStore,
            HubConnectionRegistry registry,
            IHubContext<PersonalDeckHub, IPersonalDeckClient> hubContext,
            CancellationToken ct) =>
        {
            await deviceStore.RevokeDeviceAsync(deviceId, ct).ConfigureAwait(false);

            foreach (var connId in registry.MarkRevokedAndGetConnections(deviceId))
            {
                try
                {
                    await hubContext.Clients.Client(connId).OnDeviceRevoked("Device revoked by host.").ConfigureAwait(false);
                }
                catch
                {
                    // Best-effort notification before disconnect
                }
            }

            registry.AbortConnections(deviceId);
            return Results.Ok(new { deviceId, revoked = true });
        });

        api.MapGet("/profiles/export", async (
            ConfigPortabilityService portability,
            HostIdentityAndCertProvider identity,
            CancellationToken ct) =>
        {
            var bundle = await portability.ExportBundleAsync(identity.HostId, ct).ConfigureAwait(false);
            return Results.Ok(bundle);
        });

        api.MapPost("/profiles/sync", async (
            SyncProfilesRequest request,
            ConfigPortabilityService portability,
            HostIdentityAndCertProvider identity,
            CancellationToken ct) =>
        {
            var response = await portability.CheckSyncAsync(request, identity.HostId, ct).ConfigureAwait(false);
            return Results.Ok(response);
        });

        return app;
    }
}
