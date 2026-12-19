using System.Net;
using Microsoft.Extensions.DependencyInjection;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.ValueObjects;
using PersonalDeck.Web.Services;

namespace PersonalDeck.Desktop.IntegrationTests;

public sealed class DashboardHostingAndSecurityTests : IClassFixture<DesktopHostFactory>
{
    private readonly DesktopHostFactory _factory;

    public DashboardHostingAndSecurityTests(DesktopHostFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/designer")]
    [InlineData("/actions")]
    [InlineData("/devices")]
    [InlineData("/sync")]
    public async Task EmbeddedBlazorDashboard_ServesRoutes_ToLocalhost(string route)
    {
        using var client = _factory.CreateClient();
        var response = await client.GetAsync(route);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("PersonalDeck", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EmbeddedBlazorDashboard_ServesBlazorWebJs()
    {
        using var client = _factory.CreateClient();
        var response = await client.GetAsync("/_framework/blazor.web.js");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task DashboardService_EnforcesActionAndMacroSecurityValidation()
    {
        using var scope = _factory.Services.CreateScope();
        var dashboard = scope.ServiceProvider.GetRequiredService<DashboardService>();

        // 1. Shell injection must be rejected
        var shellRes = await dashboard.SaveActionAsync(
            new DeckAction("bad.shell", "Bad", ActionKind.LaunchApp, "bad.shell"),
            new AllowlistEntry("bad.shell", "Bad", ActionKind.LaunchApp, "cmd.exe /c calc"));
        Assert.False(shellRes.Success);

        // 2. Script without SHA-256 must be rejected
        var scriptRes = await dashboard.SaveActionAsync(
            new DeckAction("bad.script", "Bad Script", ActionKind.RunAllowlistedScript, "bad.script"),
            new AllowlistEntry("bad.script", "Bad Script", ActionKind.RunAllowlistedScript, @"C:\scripts\test.ps1"));
        Assert.False(scriptRes.Success);

        // 3. Macro referencing non-allowlisted step must be rejected
        var macroRes = await dashboard.SaveActionAsync(
            new DeckAction("bad.macro", "Bad Macro", ActionKind.MultiStepMacro, "bad.macro",
                MacroSteps: [new MacroStep("unknown.step", 50)]),
            new AllowlistEntry("bad.macro", "Bad Macro", ActionKind.MultiStepMacro, "macro"));
        Assert.False(macroRes.Success);

        // 4. Valid macro referencing existing allowlisted action succeeds
        var goodMacro = await dashboard.SaveActionAsync(
            new DeckAction("good.macro", "Good Macro", ActionKind.MultiStepMacro, "good.macro",
                MacroSteps: [new MacroStep("teams.mute", 50)]),
            new AllowlistEntry("good.macro", "Good Macro", ActionKind.MultiStepMacro, "macro"));
        Assert.True(goodMacro.Success);
    }

    [Fact]
    public async Task DashboardService_ProfileCrudAndVersionedImportConflictWork()
    {
        using var scope = _factory.Services.CreateScope();
        var dashboard = scope.ServiceProvider.GetRequiredService<DashboardService>();

        var profile = new DeckProfile(
            "dev-dash",
            "Development",
            "IDE shortcuts",
            new GridLayout(3, 3),
            [new DeckButton("b1", 0, 0, "Mute", new ButtonStyle(), ActionId: "teams.mute")],
            [],
            SortOrder: 0,
            Version: 1,
            UpdatedUtc: DateTimeOffset.UtcNow,
            ContentHash: "init");

        await dashboard.SaveProfileAsync(profile);
        var overview = await dashboard.GetOverviewAsync();
        Assert.True(overview.ConfigVersion >= 1);
        Assert.True(overview.ProfileCount >= 1);

        var exportedJson = await dashboard.ExportJsonAsync();
        Assert.Contains("Development", exportedJson, StringComparison.Ordinal);

        // Invalid JSON rejected
        var badImport = await dashboard.ImportJsonAsync("{invalid");
        Assert.False(badImport.Applied);

        // Older config version rejected without forceOverwrite
        var staleJson = exportedJson.Replace($"\"configVersion\": {overview.ConfigVersion}", "\"configVersion\": 0");
        var staleImport = await dashboard.ImportJsonAsync(staleJson, forceOverwrite: false);
        Assert.False(staleImport.Applied);

        // Generate pairing QR works
        var qr = dashboard.GeneratePairingQr();
        Assert.StartsWith("data:image/png;base64,", qr.PngBase64DataUri, StringComparison.Ordinal);
        Assert.Equal(6, qr.Payload.SasCode.Length);
    }
}
