using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PersonalDeck.Application.Pairing;
using PersonalDeck.Contracts.Hubs;
using PersonalDeck.Contracts.Messages;
using PersonalDeck.Contracts.Pairing;
using PersonalDeck.Contracts.Profiles;
using PersonalDeck.Core.Interfaces;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.ValueObjects;
using PersonalDeck.Desktop.Companion;
using PersonalDeck.Desktop.Configuration;
using PersonalDeck.Desktop.Security;

namespace PersonalDeck.Desktop.IntegrationTests;

public sealed class CompanionHubTests : IClassFixture<DesktopHostFactory>
{
    private readonly DesktopHostFactory _factory;

    public CompanionHubTests(DesktopHostFactory factory) => _factory = factory;

    private RemoteControlGate Gate => _factory.Services.GetRequiredService<RemoteControlGate>();

    [Fact]
    public async Task RemoteControlOff_RefusesControlButAllowsMonitorAndMedia()
    {
        Gate.IsEnabled = false;
        await using var hub = await ConnectAsync("companion-off");
        _factory.Pc.Calls.Clear();

        Assert.False(await hub.InvokeAsync<bool>(nameof(IPersonalDeckHub.IsRemoteControlEnabledAsync)));

        var refused = await Assert.ThrowsAsync<HubException>(() => hub.InvokeAsync(nameof(IPersonalDeckHub.MovePointerAsync), 5, 5));
        Assert.Contains("Remote control is off", refused.Message);
        await Assert.ThrowsAsync<HubException>(() => hub.InvokeAsync(nameof(IPersonalDeckHub.TypeTextAsync), "hi"));
        await Assert.ThrowsAsync<HubException>(() => hub.InvokeAsync(nameof(IPersonalDeckHub.PowerAsync), PowerAction.Shutdown));
        await Assert.ThrowsAsync<HubException>(() => hub.InvokeAsync<string?>(nameof(IPersonalDeckHub.GetClipboardAsync)));
        Assert.Empty(_factory.Pc.Calls);

        var stats = await hub.InvokeAsync<SystemStatsDto>(nameof(IPersonalDeckHub.GetSystemStatsAsync));
        Assert.Equal(12.5, stats.CpuPercent);
        Assert.Equal("devenv", Assert.Single(stats.TopProcesses).Name);

        var media = await hub.InvokeAsync<MediaStateDto>(nameof(IPersonalDeckHub.GetMediaStateAsync));
        Assert.Equal("Song", media.Title);

        await hub.InvokeAsync(nameof(IPersonalDeckHub.SetVolumeAsync), 150);
        await hub.InvokeAsync(nameof(IPersonalDeckHub.SendMediaCommandAsync), MediaCommand.Next);
        Assert.Equal(["volume:100", "media:Next"], _factory.Pc.Calls);
    }

    [Fact]
    public async Task PhoneEditsADeckButton_SavedValidatedAndRemovable()
    {
        await using var hub = await ConnectAsync("deck-editor");
        var profiles = _factory.Services.GetRequiredService<IProfileRepository>();
        var before = (await profiles.GetAllAsync()).First(p => p.RootButtons.Count < p.Grid.Rows * p.Grid.Columns);
        var actionId = before.RootButtons.First(b => b.ActionId is not null).ActionId;
        var (row, col) = Enumerable.Range(0, before.Grid.Rows * before.Grid.Columns)
            .Select(i => (i / before.Grid.Columns, i % before.Grid.Columns))
            .First(spot => !before.RootButtons.Any(b => (b.Row, b.Column) == spot));
        var button = new ButtonDto("phone1", row, col, "From phone", new ButtonStyleDto("#0F766E", "#FFFFFF", "star", null, 14), actionId, null, null, 1, 1);

        await hub.InvokeAsync(nameof(IPersonalDeckHub.SaveButtonAsync), before.ProfileId, null, button);

        var saved = await profiles.GetByIdAsync(before.ProfileId);
        Assert.Equal("star", saved!.RootButtons.Single(b => b.ButtonId == "phone1").Style.IconName);
        Assert.Equal(before.Version + 1, saved.Version);

        var unknownAction = button with { ButtonId = "phone2", ActionId = "format-c" };
        var refused = await Assert.ThrowsAsync<HubException>(() =>
            hub.InvokeAsync(nameof(IPersonalDeckHub.SaveButtonAsync), before.ProfileId, null, unknownAction));
        Assert.Contains("does not exist", refused.Message);

        await hub.InvokeAsync(nameof(IPersonalDeckHub.DeleteButtonAsync), before.ProfileId, null, "phone1");
        Assert.DoesNotContain((await profiles.GetByIdAsync(before.ProfileId))!.RootButtons, b => b.ButtonId == "phone1");
    }

    [Fact]
    public async Task PhoneSavesWebsiteLists_ButCannotTurnOtherActionsIntoOne()
    {
        await using var hub = await ConnectAsync("websites");
        var allowlist = _factory.Services.GetRequiredService<IAllowlistRepository>();

        var id = await hub.InvokeAsync<string>(nameof(IPersonalDeckHub.SaveWebsitesAsync), null, "Work", "https://github.com\nhttps://mail.google.com");
        var entry = await allowlist.GetByActionIdAsync(id);
        Assert.Equal((ActionKind.OpenUrls, "https://github.com https://mail.google.com", true), (entry!.Kind, entry.ExecutableOrCommand, entry.IsEnabled));

        Assert.Equal(id, await hub.InvokeAsync<string>(nameof(IPersonalDeckHub.SaveWebsitesAsync), id, "Work", "https://example.com"));
        Assert.Equal("https://example.com", await hub.InvokeAsync<string>(nameof(IPersonalDeckHub.GetWebsitesAsync), id));

        var badUrl = await Assert.ThrowsAsync<HubException>(() =>
            hub.InvokeAsync<string>(nameof(IPersonalDeckHub.SaveWebsitesAsync), id, "Work", "file:///C:/Windows/System32/calc.exe"));
        Assert.Contains("file:///", badUrl.Message);

        // A phone must not be able to repoint an approved shortcut or script.
        var hijack = await Assert.ThrowsAsync<HubException>(() =>
            hub.InvokeAsync<string>(nameof(IPersonalDeckHub.SaveWebsitesAsync), "teams.mute", "Mute", "https://example.com"));
        Assert.Contains("Only website lists", hijack.Message);
        Assert.Equal(ActionKind.KeyboardShortcut, (await allowlist.GetByActionIdAsync("teams.mute"))!.Kind);
        await Assert.ThrowsAsync<HubException>(() => hub.InvokeAsync<string>(nameof(IPersonalDeckHub.GetWebsitesAsync), "teams.mute"));
    }

    [Fact]
    public async Task RemoteControlOn_ValidatesInputBeforeTouchingThePc()
    {
        Gate.IsEnabled = true;
        try
        {
            await using var hub = await ConnectAsync("companion-on");
            _factory.Pc.Calls.Clear();

            await hub.InvokeAsync(nameof(IPersonalDeckHub.MovePointerAsync), 99_999, -3);
            await hub.InvokeAsync(nameof(IPersonalDeckHub.MouseButtonAsync), MouseButtonKind.Right, MouseButtonAction.Click);
            await hub.InvokeAsync(nameof(IPersonalDeckHub.ScrollAsync), 0, -120);
            await hub.InvokeAsync(nameof(IPersonalDeckHub.TypeTextAsync), "héllo");
            await hub.InvokeAsync(nameof(IPersonalDeckHub.SendKeysAsync), "Alt+Tab");
            await hub.InvokeAsync(nameof(IPersonalDeckHub.PowerAsync), PowerAction.Lock);

            Assert.Equal(
                ["move:2000,-3", "button:Right:Click", "scroll:0,-120", "type:héllo", "keys:18+9", "power:Lock"],
                _factory.Pc.Calls);

            await hub.InvokeAsync(nameof(IPersonalDeckHub.SetClipboardAsync), "from phone");
            Assert.Equal("from phone", await hub.InvokeAsync<string?>(nameof(IPersonalDeckHub.GetClipboardAsync)));

            _factory.Pc.Calls.Clear();
            await Assert.ThrowsAsync<HubException>(() => hub.InvokeAsync(nameof(IPersonalDeckHub.TypeTextAsync), new string('x', CompanionLimits.MaxTypedTextLength + 1)));
            await Assert.ThrowsAsync<HubException>(() => hub.InvokeAsync(nameof(IPersonalDeckHub.SendKeysAsync), "Ctrl+Nope"));
            await Assert.ThrowsAsync<HubException>(() => hub.InvokeAsync(nameof(IPersonalDeckHub.PowerAsync), (PowerAction)42));
            Assert.Empty(_factory.Pc.Calls);
        }
        finally
        {
            Gate.IsEnabled = false;
        }
    }

    [Fact]
    public void RemoteControlGate_RemembersTheChoiceAcrossRestarts()
    {
        var options = _factory.Services.GetRequiredService<IOptions<DesktopAgentOptions>>();
        try
        {
            Gate.IsEnabled = true;
            Assert.True(new RemoteControlGate(options).IsEnabled);
            Gate.IsEnabled = false;
            Assert.False(new RemoteControlGate(options).IsEnabled);
        }
        finally
        {
            Gate.IsEnabled = false;
        }
    }

    private async Task<HubConnection> ConnectAsync(string deviceId)
    {
        using var scope = _factory.Services.CreateScope();
        var orchestrator = scope.ServiceProvider.GetRequiredService<PairingOrchestrator>();
        var identity = scope.ServiceProvider.GetRequiredService<HostIdentityAndCertProvider>();
        var qr = orchestrator.CreatePairingSession(identity.HostId, "TestLaptop", identity.CertFingerprintSha256,
            [new TransportEndpoint(TransportKind.LanWifi, "127.0.0.1", 5190, 1)]);

        using var client = _factory.CreateClient();
        var resp = await client.PostAsJsonAsync("/api/pairing/complete", new PairingHandshakeRequest(deviceId, deviceId, "pk-test", qr.PairingNonce));
        var token = (await resp.Content.ReadFromJsonAsync<PairingHandshakeResponse>())!.DeviceToken!;

        var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, DeckProtocolConstants.HubRoute), opts =>
            {
                opts.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                opts.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .AddMessagePackProtocol()
            .Build();
        await hub.StartAsync();
        return hub;
    }
}
