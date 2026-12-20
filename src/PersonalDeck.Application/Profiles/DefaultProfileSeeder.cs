using PersonalDeck.Application.Actions;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.Interfaces;
using PersonalDeck.Core.ValueObjects;

namespace PersonalDeck.Application.Profiles;

public sealed class DefaultProfileSeeder
{
    private readonly IProfileRepository _profiles;
    private readonly IActionRepository _actions;
    private readonly IAllowlistRepository _allowlist;
    private readonly IClock _clock;

    public DefaultProfileSeeder(
        IProfileRepository profiles,
        IActionRepository actions,
        IAllowlistRepository allowlist,
        IClock clock)
    {
        _profiles = profiles;
        _actions = actions;
        _allowlist = allowlist;
        _clock = clock;
    }

    public async Task<int> SeedAsync(bool resetExisting = false, CancellationToken ct = default)
    {
        var (entries, actions) = BuildDefaultActionsAndAllowlist();
        foreach (var entry in entries)
        {
            if (resetExisting || await _allowlist.GetByActionIdAsync(entry.ActionId, ct).ConfigureAwait(false) is null)
                await _allowlist.UpsertAsync(entry, ct).ConfigureAwait(false);
        }

        foreach (var action in actions)
        {
            if (resetExisting || await _actions.GetByIdAsync(action.ActionId, ct).ConfigureAwait(false) is null)
                await _actions.UpsertAsync(action, ct).ConfigureAwait(false);
        }

        var defaultProfiles = BuildDefaultProfiles(_clock.UtcNow);
        int seededCount = 0;

        foreach (var profile in defaultProfiles)
        {
            if (!resetExisting && await _profiles.GetByIdAsync(profile.ProfileId, ct).ConfigureAwait(false) is not null)
                continue;

            var dto = ProfileMapper.ToDto(profile);
            var hash = ConfigPortabilityService.ComputeBundleETag([dto], []);
            await _profiles.UpsertAsync(profile with { ContentHash = hash }, ct).ConfigureAwait(false);
            seededCount++;
        }

        return seededCount;
    }

    public static (IReadOnlyList<AllowlistEntry> Allowlist, IReadOnlyList<DeckAction> Actions) BuildDefaultActionsAndAllowlist()
    {
        var allowlist = new List<AllowlistEntry>
        {
            // 1. Microsoft Teams
            new("teams.mute", "Toggle Mute", ActionKind.KeyboardShortcut, "Ctrl+Shift+M"),
            new("teams.camera", "Toggle Camera", ActionKind.KeyboardShortcut, "Ctrl+Shift+O"),
            new("teams.raise_hand", "Raise Hand", ActionKind.KeyboardShortcut, "Ctrl+Shift+K"),
            new("teams.share_screen", "Share Screen", ActionKind.KeyboardShortcut, "Ctrl+Shift+E"),
            new("teams.leave", "Leave Call", ActionKind.KeyboardShortcut, "Ctrl+Shift+H"),

            // 2. Development
            new("dev.visualstudio", "Visual Studio", ActionKind.LaunchApp, @"C:\Program Files\Microsoft Visual Studio\2022\Community\Common7\IDE\devenv.exe"),
            new("dev.vscode", "VS Code", ActionKind.LaunchApp, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Microsoft VS Code\Code.exe")),
            new("dev.claudecode", "Claude Code", ActionKind.LaunchApp, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\wt.exe")),
            new("dev.antigravity", "Antigravity", ActionKind.LaunchApp, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Antigravity\Antigravity.exe")),

            // 3. Git / GitHub (register scripts locally with SHA-256 before enabling)
            new("git.status", "Git Status", ActionKind.RunAllowlistedScript, @"C:\PersonalDeck\Scripts\git-status.ps1", IsEnabled: false),
            new("git.pull", "Git Pull", ActionKind.RunAllowlistedScript, @"C:\PersonalDeck\Scripts\git-pull.ps1", IsEnabled: false),
            new("git.commit", "Git Commit", ActionKind.RunAllowlistedScript, @"C:\PersonalDeck\Scripts\git-commit.ps1", IsEnabled: false),
            new("git.push", "Git Push", ActionKind.RunAllowlistedScript, @"C:\PersonalDeck\Scripts\git-push.ps1", IsEnabled: false),

            // 4. Docker
            new("docker.start", "Docker Start", ActionKind.RunAllowlistedScript, @"C:\PersonalDeck\Scripts\docker-start.ps1", IsEnabled: false),
            new("docker.stop", "Docker Stop", ActionKind.RunAllowlistedScript, @"C:\PersonalDeck\Scripts\docker-stop.ps1", IsEnabled: false),
            new("docker.logs", "Docker Logs", ActionKind.RunAllowlistedScript, @"C:\PersonalDeck\Scripts\docker-logs.ps1", IsEnabled: false),
            new("docker.restart", "Docker Restart", ActionKind.RunAllowlistedScript, @"C:\PersonalDeck\Scripts\docker-restart.ps1", IsEnabled: false),

            // 5. My Project (example: point the scripts at your own repo)
            new("project.open", "Open My Project", ActionKind.RunAllowlistedScript, @"C:\PersonalDeck\Scripts\project-open.ps1", IsEnabled: false),
            new("project.build", "Build My Project", ActionKind.RunAllowlistedScript, @"C:\PersonalDeck\Scripts\project-build.ps1", IsEnabled: false),
            new("project.test", "Test My Project", ActionKind.RunAllowlistedScript, @"C:\PersonalDeck\Scripts\project-test.ps1", IsEnabled: false),

            // 6. Web API (example: a local service with Swagger and a dashboard)
            new("api.open", "Open Web API", ActionKind.RunAllowlistedScript, @"C:\PersonalDeck\Scripts\api-open.ps1", IsEnabled: false),
            new("api.swagger", "API Swagger", ActionKind.RunAllowlistedScript, @"C:\PersonalDeck\Scripts\api-swagger.ps1", IsEnabled: false),
            new("api.dashboard", "API Dashboard", ActionKind.RunAllowlistedScript, @"C:\PersonalDeck\Scripts\api-dashboard.ps1", IsEnabled: false),

            // 7. Chrome: open a set of URLs as tabs (edit the list on the dashboard's Actions page), then switch
            //    with Chrome's own shortcuts (Chrome must be the focused window)
            new("chrome.open", "Open Chrome Tabs", ActionKind.OpenUrls, "https://github.com https://mail.google.com https://www.youtube.com"),
            new("chrome.prev", "Previous Tab", ActionKind.KeyboardShortcut, "Ctrl+Shift+Tab"),
            new("chrome.next", "Next Tab", ActionKind.KeyboardShortcut, "Ctrl+Tab"),
            new("chrome.tab1", "Tab 1", ActionKind.KeyboardShortcut, "Ctrl+1"),
            new("chrome.tab2", "Tab 2", ActionKind.KeyboardShortcut, "Ctrl+2"),
            new("chrome.tab3", "Tab 3", ActionKind.KeyboardShortcut, "Ctrl+3"),
            new("chrome.newtab", "New Tab", ActionKind.KeyboardShortcut, "Ctrl+T"),
            new("chrome.closetab", "Close Tab", ActionKind.KeyboardShortcut, "Ctrl+W"),
            new("chrome.reopen", "Reopen Closed Tab", ActionKind.KeyboardShortcut, "Ctrl+Shift+T"),

            // 8. Windows Controls
            new("win.screenshot", "Screenshot", ActionKind.SystemControl, nameof(SystemControlKind.ScreenshotRegion)),
            new("win.vol.up", "Volume Up", ActionKind.SystemControl, nameof(SystemControlKind.VolumeUp)),
            new("win.vol.down", "Volume Down", ActionKind.SystemControl, nameof(SystemControlKind.VolumeDown)),
            new("win.vol.mute", "Mute Audio", ActionKind.SystemControl, nameof(SystemControlKind.VolumeMute)),
            new("win.media.playpause", "Play / Pause", ActionKind.SystemControl, nameof(SystemControlKind.MediaPlayPause)),
            new("win.lock", "Lock Screen", ActionKind.SystemControl, nameof(SystemControlKind.LockScreen))
        };

        var actions = allowlist.Select(e =>
        {
            var cooldown = e.ActionId is "win.vol.up" or "win.vol.down" ? 30 : 120;
            return new DeckAction(e.ActionId, e.DisplayName, e.Kind, e.ActionId, CooldownMs: cooldown);
        }).ToArray();

        return (allowlist, actions);
    }

    public static IReadOnlyList<DeckProfile> BuildDefaultProfiles(DateTimeOffset now)
    {
        return
        [
            CreateProfile("teams", "Microsoft Teams", "Meeting controls", 0, now,
                Btn("t1", 0, 0, "Mute", "#4F46E5", "teams.mute", "mic-off"),
                Btn("t2", 0, 1, "Camera", "#4F46E5", "teams.camera", "video"),
                Btn("t3", 0, 2, "Raise Hand", "#7C3AED", "teams.raise_hand", "hand"),
                Btn("t4", 1, 0, "Share Screen", "#0284C7", "teams.share_screen", "share"),
                Btn("t5", 1, 1, "Leave Call", "#DC2626", "teams.leave", "hang-up")),

            CreateProfile("development", "Development", "IDE & AI tools", 1, now,
                Btn("d1", 0, 0, "Visual Studio", "#6D28D9", "dev.visualstudio", "code"),
                Btn("d2", 0, 1, "VS Code", "#0284C7", "dev.vscode", "code"),
                Btn("d3", 0, 2, "Claude Code", "#D97706", "dev.claudecode", "terminal"),
                Btn("d4", 1, 0, "Antigravity", "#0EA5E9", "dev.antigravity", "launch")),

            CreateProfile("git", "Git / GitHub", "Source control", 2, now,
                Btn("g1", 0, 0, "Git Status", "#1E293B", "git.status", "branch"),
                Btn("g2", 0, 1, "Git Pull", "#0284C7", "git.pull", "download"),
                Btn("g3", 0, 2, "Git Commit", "#16A34A", "git.commit", "check"),
                Btn("g4", 1, 0, "Git Push", "#D97706", "git.push", "upload")),

            CreateProfile("docker", "Docker", "Container controls", 3, now,
                Btn("dk1", 0, 0, "Start", "#16A34A", "docker.start", "play"),
                Btn("dk2", 0, 1, "Stop", "#DC2626", "docker.stop", "stop"),
                Btn("dk3", 0, 2, "Logs", "#0284C7", "docker.logs", "logs"),
                Btn("dk4", 1, 0, "Restart", "#D97706", "docker.restart", "refresh")),

            CreateProfile("my-project", "My Project", "Open, build & test a project", 4, now,
                Btn("mp1", 0, 0, "Open", "#1E293B", "project.open", "folder"),
                Btn("mp2", 0, 1, "Build", "#0284C7", "project.build", "build"),
                Btn("mp3", 0, 2, "Test", "#16A34A", "project.test", "check")),

            CreateProfile("web-api", "Web API", "Local API, Swagger & dashboard", 5, now,
                Btn("api1", 0, 0, "Open API", "#1E293B", "api.open", "globe"),
                Btn("api2", 0, 1, "Swagger", "#16A34A", "api.swagger", "code"),
                Btn("api3", 0, 2, "Dashboard", "#0284C7", "api.dashboard", "monitor")),

            CreateProfile("chrome", "Chrome", "Open your tabs & switch between them", 6, now,
                Btn("c1", 0, 0, "Open Tabs", "#16A34A", "chrome.open", "globe"),
                Btn("c2", 0, 1, "Prev Tab", "#1E293B", "chrome.prev", "previous"),
                Btn("c3", 0, 2, "Next Tab", "#1E293B", "chrome.next", "next"),
                Btn("c4", 1, 0, "Tab 1", "#0284C7", "chrome.tab1", "star"),
                Btn("c5", 1, 1, "Tab 2", "#0284C7", "chrome.tab2", "star"),
                Btn("c6", 1, 2, "Tab 3", "#0284C7", "chrome.tab3", "star"),
                Btn("c7", 2, 0, "New Tab", "#4F46E5", "chrome.newtab", "launch"),
                Btn("c8", 2, 1, "Close Tab", "#DC2626", "chrome.closetab", "stop"),
                Btn("c9", 2, 2, "Reopen", "#D97706", "chrome.reopen", "refresh")),

            CreateProfile("windows", "Windows Controls", "Volume, media & system", 7, now,
                Btn("w1", 0, 0, "Screenshot", "#0284C7", "win.screenshot", "camera"),
                Btn("w2", 0, 1, "Vol +", "#1E293B", "win.vol.up", "volume"),
                Btn("w3", 0, 2, "Vol -", "#1E293B", "win.vol.down", "volume"),
                Btn("w4", 1, 0, "Mute", "#D97706", "win.vol.mute", "mute"),
                Btn("w5", 1, 1, "Play/Pause", "#16A34A", "win.media.playpause", "play"),
                Btn("w6", 1, 2, "Lock PC", "#DC2626", "win.lock", "lock"))
        ];
    }

    private static DeckProfile CreateProfile(
        string id,
        string name,
        string desc,
        int sort,
        DateTimeOffset now,
        params DeckButton[] buttons)
        => new(id, name, desc, new GridLayout(3, 3), buttons, [], sort, 1, now, string.Empty);

    private static DeckButton Btn(string id, int row, int col, string label, string bgHex, string actionId, string icon)
        => new(id, row, col, label, new ButtonStyle(BackgroundHex: bgHex, IconName: icon), ActionId: actionId);
}
