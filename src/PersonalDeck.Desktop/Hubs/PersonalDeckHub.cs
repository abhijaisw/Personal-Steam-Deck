using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using PersonalDeck.Application.Actions;
using PersonalDeck.Application.Profiles;
using PersonalDeck.Contracts.Hubs;
using PersonalDeck.Contracts.Messages;
using PersonalDeck.Contracts.Profiles;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.Interfaces;
using PersonalDeck.Desktop.Companion;
using PersonalDeck.Desktop.Configuration;
using PersonalDeck.Desktop.Executors;
using PersonalDeck.Desktop.Pipeline;
using PersonalDeck.Desktop.Security;

namespace PersonalDeck.Desktop.Hubs;

[Authorize]
public sealed class PersonalDeckHub : Hub<IPersonalDeckClient>, IPersonalDeckHub
{
    private readonly ActionDispatchService _dispatch;
    private readonly ActionExecutionChannel _queue;
    private readonly ConfigPortabilityService _portability;
    private readonly IProfileRepository _profileRepository;
    private readonly HubConnectionRegistry _registry;
    private readonly HostIdentityAndCertProvider _identity;
    private readonly IOptions<DesktopAgentOptions> _options;
    private readonly IClock _clock;
    private readonly IPcController _pc;
    private readonly RemoteControlGate _remoteControl;
    private readonly IActionRepository _actionRepository;
    private readonly IAllowlistRepository _allowlist;

    // One edit at a time, so two phones editing the same profile can't lose each other's change.
    private static readonly SemaphoreSlim EditGate = new(1, 1);

    public PersonalDeckHub(
        ActionDispatchService dispatch,
        ActionExecutionChannel queue,
        ConfigPortabilityService portability,
        IProfileRepository profileRepository,
        HubConnectionRegistry registry,
        HostIdentityAndCertProvider identity,
        IOptions<DesktopAgentOptions> options,
        IClock clock,
        IPcController pc,
        RemoteControlGate remoteControl,
        IActionRepository actionRepository,
        IAllowlistRepository allowlist)
    {
        _allowlist = allowlist;
        _actionRepository = actionRepository;
        _pc = pc;
        _remoteControl = remoteControl;
        _dispatch = dispatch;
        _queue = queue;
        _portability = portability;
        _profileRepository = profileRepository;
        _registry = registry;
        _identity = identity;
        _options = options;
        _clock = clock;
    }

    public override Task OnConnectedAsync()
    {
        var deviceId = GetDeviceId();
        _registry.Register(deviceId, Context.ConnectionId, Context.Abort);
        return base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        var deviceId = GetDeviceId();
        _registry.Unregister(deviceId, Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }

    public async ValueTask<ExecuteButtonAck> ExecuteButtonAsync(ExecuteButtonRequest request)
    {
        var deviceId = GetDeviceId();
        if (_registry.IsRevoked(deviceId))
        {
            Context.Abort();
            return new ExecuteButtonAck(
                request.CommandId,
                false,
                (int)ExecutionStatus.RejectedUnauthorized,
                "Device has been revoked.",
                _clock.UtcTicks);
        }

        var ack = await _dispatch.ValidateAndAcceptAsync(request, Context.ConnectionAborted).ConfigureAwait(false);
        if (!ack.Accepted)
            return ack;

        var ackDurationMs = TimeSpan.FromTicks(Math.Max(0, ack.ServerReceivedUtcTicks - request.ClientSentUtcTicks)).TotalMilliseconds;
        var workItem = new QueuedActionWorkItem(
            request,
            Context.ConnectionId,
            GetDeviceId(),
            _clock.UtcTicks,
            ackDurationMs);

        if (!_queue.TryEnqueue(workItem))
        {
            return new ExecuteButtonAck(
                request.CommandId,
                false,
                (int)ExecutionStatus.Failed,
                "Execution queue is full (backpressure).",
                _clock.UtcTicks);
        }

        return ack;
    }

    public async ValueTask<HostStatusSnapshot> GetHostStatusAsync()
    {
        var (version, etag) = await _profileRepository.GetBundleVersionAsync(Context.ConnectionAborted).ConfigureAwait(false);
        return new HostStatusSnapshot(
            _identity.HostId,
            _options.Value.HostName,
            ActiveWindowTitle: null,
            ActiveProcessName: null,
            IsMuted: false,
            BatteryPercent: null,
            ConfigVersion: version,
            ConfigETag: etag,
            ServerUtcTicks: _clock.UtcTicks);
    }

    public async ValueTask<SyncProfilesResponse> SyncProfilesAsync(SyncProfilesRequest request)
    {
        return await _portability.CheckSyncAsync(request, _identity.HostId, Context.ConnectionAborted).ConfigureAwait(false);
    }

    public async ValueTask PingAsync(long clientSentUtcTicks)
    {
        await Clients.Caller.OnPong(clientSentUtcTicks, _clock.UtcTicks).ConfigureAwait(false);
    }

    public ValueTask<SystemStatsDto> GetSystemStatsAsync() => ValueTask.FromResult(Run(_pc.GetSystemStats));

    public async ValueTask<MediaStateDto> GetMediaStateAsync()
    {
        RequireNotRevoked();
        try { return await _pc.GetMediaStateAsync().ConfigureAwait(false); }
        catch (Exception ex) when (IsPcFailure(ex)) { throw new HubException(ex.Message); }
    }

    public ValueTask SendMediaCommandAsync(MediaCommand command)
        => Do(() => _pc.SendMediaCommand(Defined(command)));

    public ValueTask SetVolumeAsync(int percent) => Do(() => _pc.SetVolume(Math.Clamp(percent, 0, 100)));
    public ValueTask SetMutedAsync(bool muted) => Do(() => _pc.SetMuted(muted));
    public ValueTask SetMicMutedAsync(bool muted) => Do(() => _pc.SetMicMuted(muted));

    public ValueTask<bool> IsRemoteControlEnabledAsync() => ValueTask.FromResult(_remoteControl.IsEnabled);

    public ValueTask MovePointerAsync(int dx, int dy)
        => Control(() => _pc.MovePointer(ClampDelta(dx), ClampDelta(dy)));

    public ValueTask MouseButtonAsync(MouseButtonKind button, MouseButtonAction action)
        => Control(() => _pc.MouseButton(Defined(button), Defined(action)));

    public ValueTask ScrollAsync(int dx, int dy)
        => Control(() => _pc.Scroll(ClampDelta(dx), ClampDelta(dy)));

    public ValueTask TypeTextAsync(string text)
        => Control(() => _pc.TypeText(Bounded(text, CompanionLimits.MaxTypedTextLength)));

    public ValueTask SendKeysAsync(string shortcut)
    {
        if (!KeyboardShortcutParser.TryParse(shortcut, out var parsed, out var error))
            throw new HubException(error);
        return Control(() => _pc.SendKeys(parsed!.Modifiers, parsed.PrimaryKey));
    }

    public ValueTask SetClipboardAsync(string text)
        => Control(() => _pc.SetClipboard(Bounded(text, CompanionLimits.MaxClipboardLength)));

    public ValueTask<string?> GetClipboardAsync()
    {
        RequireRemoteControl();
        var text = Run(_pc.GetClipboard);
        return ValueTask.FromResult(text is { Length: > CompanionLimits.MaxClipboardLength } ? text[..CompanionLimits.MaxClipboardLength] : text);
    }

    public ValueTask PowerAsync(PowerAction action) => Control(() => _pc.Power(Defined(action)));

    public ValueTask SaveButtonAsync(string profileId, string? folderId, ButtonDto button) =>
        EditProfileAsync(profileId, (profile, actionIds) =>
            ProfileEditor.UpsertButton(profile, folderId, ProfileMapper.ToEntity(button?.Style is null ? throw new HubException("Button is required.") : button), actionIds));

    public ValueTask DeleteButtonAsync(string profileId, string? folderId, string buttonId) =>
        EditProfileAsync(profileId, (profile, _) => ProfileEditor.RemoveButton(profile, folderId, buttonId));

    public async ValueTask<string> SaveWebsitesAsync(string? actionId, string name, string urls)
    {
        RequireNotRevoked();
        name = name?.Trim() ?? string.Empty;
        if (name.Length is 0 or > ProfileEditor.MaxLabelLength)
            throw new HubException($"Give the website list a name of 1-{ProfileEditor.MaxLabelLength} characters.");
        if (!UrlList.TryParse(urls, out var list, out var error))
            throw new HubException(error);

        var ct = Context.ConnectionAborted;
        await EditGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (actionId is null)
                actionId = "web." + Guid.NewGuid().ToString("N")[..8];
            else if ((await _allowlist.GetByActionIdAsync(actionId, ct).ConfigureAwait(false))?.Kind != ActionKind.OpenUrls)
                throw new HubException("Only website lists can be changed from the phone.");

            await _allowlist.UpsertAsync(new Core.Entities.AllowlistEntry(actionId, name, ActionKind.OpenUrls, string.Join(' ', list)), ct).ConfigureAwait(false);
            await _actionRepository.UpsertAsync(new Core.Entities.DeckAction(actionId, name, ActionKind.OpenUrls, actionId), ct).ConfigureAwait(false);
            return actionId;
        }
        finally
        {
            EditGate.Release();
        }
    }

    public async ValueTask<string> GetWebsitesAsync(string actionId)
    {
        RequireNotRevoked();
        var entry = await _allowlist.GetByActionIdAsync(actionId, Context.ConnectionAborted).ConfigureAwait(false);
        return entry?.Kind == ActionKind.OpenUrls ? entry.ExecutableOrCommand : throw new HubException("That website list no longer exists on the laptop.");
    }

    public ValueTask<string[]> GetWakeAddressesAsync() => ValueTask.FromResult(Run(WakeOnLanInfo.GetMacAddresses));

    private async ValueTask EditProfileAsync(string profileId, Func<Core.Entities.DeckProfile, ISet<string>, Core.Entities.DeckProfile> edit)
    {
        RequireNotRevoked();
        var ct = Context.ConnectionAborted;
        await EditGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var profile = await _profileRepository.GetByIdAsync(profileId, ct).ConfigureAwait(false)
                ?? throw new HubException("That profile no longer exists on the laptop.");
            var actionIds = (await _actionRepository.GetAllAsync(ct).ConfigureAwait(false)).Select(a => a.ActionId).ToHashSet(StringComparer.Ordinal);

            Core.Entities.DeckProfile edited;
            try { edited = edit(profile, actionIds); }
            catch (ArgumentException ex) { throw new HubException(ex.Message); }

            await _profileRepository.UpsertAsync(ProfileEditor.Stamp(edited, _clock.UtcNow), ct).ConfigureAwait(false);
        }
        finally
        {
            EditGate.Release();
        }
    }

    private ValueTask Control(Action work)
    {
        RequireRemoteControl();
        return Do(work);
    }

    private ValueTask Do(Action work)
    {
        Run(() => { work(); return 0; });
        return ValueTask.CompletedTask;
    }

    /// <summary>Runs a PC call, turning its failure into a message the phone can show.</summary>
    private T Run<T>(Func<T> work)
    {
        RequireNotRevoked();
        try { return work(); }
        catch (Exception ex) when (IsPcFailure(ex)) { throw new HubException(ex.Message); }
    }

    private static bool IsPcFailure(Exception ex)
        => ex is InvalidOperationException or System.Runtime.InteropServices.COMException or System.ComponentModel.Win32Exception;

    private void RequireRemoteControl()
    {
        if (!_remoteControl.IsEnabled)
            throw new HubException(CompanionLimits.RemoteControlDisabledMessage);
    }

    private void RequireNotRevoked()
    {
        if (_registry.IsRevoked(GetDeviceId()))
        {
            Context.Abort();
            throw new HubException("Device has been revoked.");
        }
    }

    private static int ClampDelta(int value) => Math.Clamp(value, -CompanionLimits.MaxPointerDelta, CompanionLimits.MaxPointerDelta);

    private static string Bounded(string? text, int max)
    {
        if (text is null)
            throw new HubException("Text is required.");
        if (text.Length > max)
            throw new HubException($"Text is too long (max {max} characters).");
        return text;
    }

    private static TEnum Defined<TEnum>(TEnum value) where TEnum : struct, Enum
        => Enum.IsDefined(value) ? value : throw new HubException($"Unknown {typeof(TEnum).Name} '{value}'.");

    private string GetDeviceId()
        => Context.User?.FindFirstValue(ClaimTypes.NameIdentifier) ?? Context.ConnectionId;
}
