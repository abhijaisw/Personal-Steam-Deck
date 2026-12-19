using MessagePack;

namespace PersonalDeck.Contracts.Messages;

// Companion features beyond deck buttons: trackpad, keyboard, clipboard, power, monitor, media.
// Methods that control the laptop throw HubException with RemoteControlDisabledMessage until the user enables them on the laptop.

public enum MouseButtonKind { Left = 0, Right = 1, Middle = 2 }

public enum MouseButtonAction { Click = 0, Down = 1, Up = 2 }

public enum PowerAction { Lock = 0, Sleep = 1, Restart = 2, Shutdown = 3 }

public enum MediaCommand { PlayPause = 0, Next = 1, Previous = 2 }

public static class CompanionLimits
{
    public const string RemoteControlDisabledMessage = "Remote control is off. Enable it in the PersonalDeck tray menu on the laptop.";
    public const int MaxTypedTextLength = 2_000;
    public const int MaxClipboardLength = 100_000;
    public const int MaxPointerDelta = 2_000;
}

[MessagePackObject]
public sealed record DiskStatDto(
    [property: Key(0)] string Name,
    [property: Key(1)] double UsedGb,
    [property: Key(2)] double TotalGb);

[MessagePackObject]
public sealed record ProcessStatDto(
    [property: Key(0)] string Name,
    [property: Key(1)] double CpuPercent,
    [property: Key(2)] double MemoryMb);

[MessagePackObject]
public sealed record SystemStatsDto(
    [property: Key(0)] double CpuPercent,
    [property: Key(1)] double MemoryUsedGb,
    [property: Key(2)] double MemoryTotalGb,
    [property: Key(3)] double? GpuPercent,
    [property: Key(4)] IReadOnlyList<DiskStatDto> Disks,
    [property: Key(5)] double NetworkDownKbps,
    [property: Key(6)] double NetworkUpKbps,
    [property: Key(7)] IReadOnlyList<ProcessStatDto> TopProcesses);

[MessagePackObject]
public sealed record MediaStateDto(
    [property: Key(0)] string? Title,
    [property: Key(1)] string? Artist,
    [property: Key(2)] string? SourceApp,
    [property: Key(3)] bool IsPlaying,
    [property: Key(4)] int VolumePercent,
    [property: Key(5)] bool IsMuted,
    [property: Key(6)] bool IsMicMuted);
