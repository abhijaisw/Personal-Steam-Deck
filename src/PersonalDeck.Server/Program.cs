using System.Net;
using PersonalDeck.Application;
using PersonalDeck.Application.Profiles;
using PersonalDeck.Contracts.Profiles;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.ValueObjects;
using PersonalDeck.Infrastructure;
using PersonalDeck.Infrastructure.Security;
using PersonalDeck.Web;
using PersonalDeck.Web.Services;

var builder = WebApplication.CreateBuilder(args);

var dataDir = builder.Configuration["PersonalDeck:DataDirectory"]
    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PersonalDeckServer");
Directory.CreateDirectory(dataDir);
var dbPath = Path.Combine(dataDir, "personaldeck_server.db");

builder.Services.AddPersonalDeckApplication();
builder.Services.AddPersonalDeckInfrastructure($"Data Source={dbPath};Pooling=True");
builder.Services.AddSingleton<IDashboardHostContext, StandaloneDashboardHostContext>();
builder.Services.AddPersonalDeckWebDashboard();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var seeder = scope.ServiceProvider.GetRequiredService<PersonalDeck.Application.Profiles.DefaultProfileSeeder>();
    await seeder.SeedAsync(resetExisting: false).ConfigureAwait(false);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseAntiforgery();
app.MapStaticAssets();

app.MapGet("/health", () => Results.Ok(new { status = "healthy", mode = "standalone-server" }));

app.MapGet("/api/profiles/export", async (
    ConfigPortabilityService portability,
    IDashboardHostContext host,
    CancellationToken ct) =>
{
    var bundle = await portability.ExportBundleAsync(host.HostId, ct).ConfigureAwait(false);
    return Results.Ok(bundle);
});

app.MapPost("/api/profiles/sync", async (
    SyncProfilesRequest request,
    ConfigPortabilityService portability,
    IDashboardHostContext host,
    CancellationToken ct) =>
{
    var response = await portability.CheckSyncAsync(request, host.HostId, ct).ConfigureAwait(false);
    return Results.Ok(response);
});

app.MapRazorComponents<PersonalDeck.Web.Components.App>()
   .AddInteractiveServerRenderMode();

await app.RunAsync().ConfigureAwait(false);

public partial class Program;

internal sealed class StandaloneDashboardHostContext : IDashboardHostContext
{
    private static readonly string EphemeralFingerprint = GenerateFallbackFingerprint();

    public string HostId => "standalone-server";
    public string HostName => $"{Environment.MachineName} (Server)";
    public int Port => 5192;
    public string CertFingerprintSha256 => EphemeralFingerprint;
    public int ConnectedDeviceCount => 0;
    public bool IsEmbeddedDesktopAgent => false;

    public IReadOnlyList<TransportEndpoint> GetEndpoints()
        => [new TransportEndpoint(TransportKind.LanWifi, "127.0.0.1", Port, 1)];

    public Task NotifyAndDisconnectRevokedDeviceAsync(string deviceId, CancellationToken ct = default)
        => Task.CompletedTask;

    private static string GenerateFallbackFingerprint()
    {
        using var cert = TlsCertificateManager.CreateSelfSignedServerCertificate("standalone", [IPAddress.Loopback]);
        return TlsCertificateManager.GetSha256Fingerprint(cert);
    }
}
