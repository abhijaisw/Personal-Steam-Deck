using System.Runtime.Versioning;
using Microsoft.Extensions.Options;
using PersonalDeck.Application.Pairing;
using PersonalDeck.Desktop.Companion;
using PersonalDeck.Desktop.Configuration;
using PersonalDeck.Desktop.Host;
using PersonalDeck.Desktop.Hubs;
using PersonalDeck.Desktop.Security;

namespace PersonalDeck.Desktop.UI;

[SupportedOSPlatform("windows")]
public sealed class TrayApplicationContext : ApplicationContext
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _statusItem;
    private readonly ToolStripMenuItem _startupItem;
    private readonly ToolStripMenuItem _remoteControlItem;
    private readonly Func<Task> _restartServerAsync;
    private readonly Func<Task> _stopServerAsync;
    private WebApplication _app;

    public TrayApplicationContext(
        WebApplication app,
        Func<Task> restartServerAsync,
        Func<Task> stopServerAsync)
    {
        _app = app;
        _restartServerAsync = restartServerAsync;
        _stopServerAsync = stopServerAsync;

        _statusItem = new ToolStripMenuItem("Starting...") { Enabled = false };
        _startupItem = new ToolStripMenuItem("Start with Windows")
        {
            Checked = WindowsStartupManager.IsStartupEnabled(),
            CheckOnClick = true
        };
        _startupItem.Click += (_, _) => WindowsStartupManager.SetStartupEnabled(_startupItem.Checked);

        // Read from the live app on every click: a server restart creates a new gate.
        _remoteControlItem = new ToolStripMenuItem("Allow remote control from phones") { CheckOnClick = true };
        _remoteControlItem.Click += (_, _) =>
            _app.Services.GetRequiredService<RemoteControlGate>().IsEnabled = _remoteControlItem.Checked;

        var pairItem = new ToolStripMenuItem("Pair Android Phone (QR)...");
        pairItem.Click += (_, _) => ShowPairingQr();

        var restartItem = new ToolStripMenuItem("Restart Server");
        restartItem.Click += async (_, _) =>
        {
            _statusItem.Text = "Restarting...";
            await _restartServerAsync().ConfigureAwait(true);
            UpdateStatus();
        };

        var exitItem = new ToolStripMenuItem("Exit");
        exitItem.Click += async (_, _) => await ExitAsync().ConfigureAwait(true);

        var menu = new ContextMenuStrip();
        menu.Items.Add(_statusItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(pairItem);
        menu.Items.Add(restartItem);
        menu.Items.Add(_startupItem);
        menu.Items.Add(_remoteControlItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "PersonalDeck Desktop Agent",
            ContextMenuStrip = menu,
            Visible = true
        };

        AttachAppEvents();
        UpdateStatus();
    }

    public void UpdateHostInstance(WebApplication newApp)
    {
        _app = newApp;
        AttachAppEvents();
        UpdateStatus();
    }

    private void AttachAppEvents()
    {
        var registry = _app.Services.GetRequiredService<HubConnectionRegistry>();
        registry.ConnectionsChanged += () =>
        {
            if (_notifyIcon.ContextMenuStrip is { IsHandleCreated: true } strip)
                strip.BeginInvoke(UpdateStatus);
        };
    }

    private void UpdateStatus()
    {
        var opts = _app.Services.GetRequiredService<IOptions<DesktopAgentOptions>>().Value;
        var registry = _app.Services.GetRequiredService<HubConnectionRegistry>();
        _remoteControlItem.Checked = _app.Services.GetRequiredService<RemoteControlGate>().IsEnabled;
        _statusItem.Text = $"Listening :{opts.Port} | {registry.ConnectedDeviceCount} device(s)";
    }

    private void ShowPairingQr()
    {
        var orchestrator = _app.Services.GetRequiredService<PairingOrchestrator>();
        var identity = _app.Services.GetRequiredService<HostIdentityAndCertProvider>();
        var opts = _app.Services.GetRequiredService<IOptions<DesktopAgentOptions>>().Value;

        var endpoints = HostIdentityAndCertProvider.DiscoverLocalEndpoints(opts.Port);
        var payload = orchestrator.CreatePairingSession(
            identity.HostId,
            opts.HostName,
            identity.CertFingerprintSha256,
            endpoints);

        using var form = new PairingQrForm(payload);
        form.ShowDialog();
    }

    private async Task ExitAsync()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        await _stopServerAsync().ConfigureAwait(true);
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
        }
        base.Dispose(disposing);
    }
}
