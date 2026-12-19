using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace PersonalDeck.Desktop.Companion;

/// <summary>Default speaker and microphone volume and mute, through the Windows Core Audio endpoint API.</summary>
[SupportedOSPlatform("windows")]
internal static class CoreAudio
{
    private const int Render = 0;   // eRender: speakers
    private const int Capture = 1;  // eCapture: microphone
    private const int Multimedia = 1;
    private const int Communications = 2;

    public static (int Percent, bool Muted) GetSpeaker()
    {
        var v = Endpoint(Render, Multimedia);
        Marshal.ThrowExceptionForHR(v.GetMasterVolumeLevelScalar(out var level));
        Marshal.ThrowExceptionForHR(v.GetMute(out var muted));
        return ((int)Math.Round(level * 100), muted);
    }

    public static void SetSpeakerVolume(int percent)
    {
        var ctx = Guid.Empty;
        Marshal.ThrowExceptionForHR(Endpoint(Render, Multimedia).SetMasterVolumeLevelScalar(Math.Clamp(percent, 0, 100) / 100f, ref ctx));
    }

    public static void SetSpeakerMuted(bool muted)
    {
        var ctx = Guid.Empty;
        Marshal.ThrowExceptionForHR(Endpoint(Render, Multimedia).SetMute(muted, ref ctx));
    }

    /// <summary>Null when the PC has no microphone.</summary>
    public static bool? GetMicMuted()
    {
        var v = TryEndpoint(Capture, Communications);
        if (v is null)
            return null;
        Marshal.ThrowExceptionForHR(v.GetMute(out var muted));
        return muted;
    }

    public static void SetMicMuted(bool muted)
    {
        var v = TryEndpoint(Capture, Communications) ?? throw new InvalidOperationException("No microphone found.");
        var ctx = Guid.Empty;
        Marshal.ThrowExceptionForHR(v.SetMute(muted, ref ctx));
    }

    private static IAudioEndpointVolume Endpoint(int flow, int role)
        => TryEndpoint(flow, role) ?? throw new InvalidOperationException("No audio output device found.");

    private static IAudioEndpointVolume? TryEndpoint(int flow, int role)
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        if (enumerator.GetDefaultAudioEndpoint(flow, role, out var device) != 0 || device is null)
            return null;

        var iid = typeof(IAudioEndpointVolume).GUID;
        Marshal.ThrowExceptionForHR(device.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out var volume));
        return (IAudioEndpointVolume)volume;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice? device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IntPtr notify);
        int UnregisterControlChangeNotify(IntPtr notify);
        int GetChannelCount(out uint count);
        int SetMasterVolumeLevel(float levelDb, ref Guid context);
        int SetMasterVolumeLevelScalar(float level, ref Guid context);
        int GetMasterVolumeLevel(out float levelDb);
        int GetMasterVolumeLevelScalar(out float level);
        int SetChannelVolumeLevel(uint channel, float levelDb, ref Guid context);
        int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
        int GetChannelVolumeLevel(uint channel, out float levelDb);
        int GetChannelVolumeLevelScalar(uint channel, out float level);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}
