using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.Interfaces;
using PersonalDeck.Contracts.Messages;
using PersonalDeck.Desktop.Companion;

namespace PersonalDeck.Desktop.IntegrationTests;

/// <summary>Records what the hub asked the PC to do.</summary>
public sealed class FakePcController : IPcController
{
    public ConcurrentQueue<string> Calls { get; } = new();
    public string? Clipboard { get; set; }

    public SystemStatsDto GetSystemStats()
        => new(12.5, 7.9, 16, 3, [new DiskStatDto("C:", 200, 500)], 100, 20, [new ProcessStatDto("devenv", 9.5, 1200)]);

    public Task<MediaStateDto> GetMediaStateAsync()
        => Task.FromResult(new MediaStateDto("Song", "Artist", "Spotify", true, 40, false, false));

    public void SendMediaCommand(MediaCommand command) => Calls.Enqueue($"media:{command}");
    public void SetVolume(int percent) => Calls.Enqueue($"volume:{percent}");
    public void SetMuted(bool muted) => Calls.Enqueue($"muted:{muted}");
    public void SetMicMuted(bool muted) => Calls.Enqueue($"mic:{muted}");
    public void MovePointer(int dx, int dy) => Calls.Enqueue($"move:{dx},{dy}");
    public void MouseButton(MouseButtonKind button, MouseButtonAction action) => Calls.Enqueue($"button:{button}:{action}");
    public void Scroll(int dx, int dy) => Calls.Enqueue($"scroll:{dx},{dy}");
    public void TypeText(string text) => Calls.Enqueue($"type:{text}");
    public void SendKeys(IReadOnlyList<ushort> modifiers, ushort key) => Calls.Enqueue($"keys:{string.Join('+', modifiers)}+{key}");
    public void SetClipboard(string text) => Clipboard = text;
    public string? GetClipboard() => Clipboard;
    public void Power(PowerAction action) => Calls.Enqueue($"power:{action}");
}

public sealed class TestActionExecutor : IActionExecutor
{
    public ConcurrentBag<string> ExecutedActionIds { get; } = [];
    public int SimulatedDelayMs { get; set; }

    public bool CanExecute(ActionKind kind) => kind != ActionKind.MultiStepMacro;

    public async Task<ActionExecutionResult> ExecuteAsync(
        AllowlistEntry allowlistEntry,
        DeckAction? action,
        CancellationToken ct = default)
    {
        if (SimulatedDelayMs > 0)
            await Task.Delay(SimulatedDelayMs, ct).ConfigureAwait(false);

        ExecutedActionIds.Add(allowlistEntry.ActionId);
        return new ActionExecutionResult(ExecutionStatus.Succeeded, SimulatedDelayMs, "Simulated OK");
    }
}

public sealed class DesktopHostFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"pd_int_{Guid.NewGuid():N}");
    public TestActionExecutor TestExecutor { get; } = new();
    public FakePcController Pc { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["PersonalDeck:Port"] = "5190",
                ["PersonalDeck:HostName"] = "TestLaptop",
                ["PersonalDeck:DataDirectory"] = _tempDir,
                ["PersonalDeck:EnableTrayUi"] = "false",
                ["PersonalDeck:EnableLanDiscovery"] = "false",
                ["PersonalDeck:BindAllInterfaces"] = "false",
                ["PersonalDeck:QueueCapacity"] = "128"
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IActionExecutor>();
            services.AddSingleton<IActionExecutor>(TestExecutor);
            services.RemoveAll<IPcController>();
            services.AddSingleton<IPcController>(Pc); // tests must never drive the real mouse, keyboard or power
        });
    }

    public async Task InitializeAsync()
    {
        using var scope = Services.CreateScope();
        var allowlist = scope.ServiceProvider.GetRequiredService<IAllowlistRepository>();
        var actions = scope.ServiceProvider.GetRequiredService<IActionRepository>();

        await allowlist.UpsertAsync(new AllowlistEntry("teams.mute", "Teams Mute", ActionKind.KeyboardShortcut, "Ctrl+Shift+M"));
        await actions.UpsertAsync(new DeckAction("teams.mute", "Teams Mute", ActionKind.KeyboardShortcut, "teams.mute", CooldownMs: 0));
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            // Ignore temp cleanup locks
        }
    }
}
