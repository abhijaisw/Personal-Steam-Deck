namespace PersonalDeck.Core.Enums;

public enum ActionKind
{
    KeyboardShortcut = 0,
    LaunchApp = 1,
    RunAllowlistedScript = 2,
    SystemControl = 3,
    MultiStepMacro = 4,
    NavigateFolder = 5,
    SwitchProfile = 6,
    OpenUrls = 7
}

public enum SystemControlKind
{
    VolumeUp = 0,
    VolumeDown = 1,
    VolumeMute = 2,
    MediaPlayPause = 3,
    MediaNext = 4,
    MediaPrevious = 5,
    ScreenshotRegion = 6,
    LockScreen = 7
}

public enum TransportKind
{
    Usb = 0,
    LanWifi = 1,
    Bluetooth = 2,
    HybridWifiBluetooth = 3,
    PrivateVpn = 4
}

public enum ConnectionState
{
    Disconnected = 0,
    Connecting = 1,
    Connected = 2,
    Reconnecting = 3,
    Revoked = 4
}

public enum ExecutionStatus
{
    Accepted = 0,
    Succeeded = 1,
    Failed = 2,
    RejectedNotAllowlisted = 3,
    RejectedUnauthorized = 4,
    Debounced = 5,
    DuplicateIgnored = 6
}
