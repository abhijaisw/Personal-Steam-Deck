using System.Runtime.InteropServices;

namespace PersonalDeck.Desktop.Executors;

internal static class Win32NativeMethods
{
    internal const uint InputKeyboard = 1;
    internal const uint KeyEventFKeyUp = 0x0002;
    internal const uint KeyEventFExtendedKey = 0x0001;

    internal const ushort VkShift = 0x10;
    internal const ushort VkControl = 0x11;
    internal const ushort VkMenu = 0x12; // Alt
    internal const ushort VkLWin = 0x5B;
    internal const ushort VkVolumeMute = 0xAD;
    internal const ushort VkVolumeDown = 0xAE;
    internal const ushort VkVolumeUp = 0xAF;
    internal const ushort VkMediaNextTrack = 0xB0;
    internal const ushort VkMediaPrevTrack = 0xB1;
    internal const ushort VkMediaPlayPause = 0xB3;

    [StructLayout(LayoutKind.Sequential)]
    internal struct Input
    {
        public uint Type;
        public InputUnion Union;
    }

    [StructLayout(LayoutKind.Explicit)]
    internal struct InputUnion
    {
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public KeyboardInput Keyboard;
        [FieldOffset(0)] public HardwareInput Hardware;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MouseInput
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint DwFlags;
        public uint Time;
        public nint DwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct KeyboardInput
    {
        public ushort WVk;
        public ushort WScan;
        public uint DwFlags;
        public uint Time;
        public nint DwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct HardwareInput
    {
        public uint UMsg;
        public ushort WParamL;
        public ushort WParamH;
    }

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern uint SendInput(uint nInputs, Input[] pInputs, int cbSize);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool LockWorkStation();

    internal const uint InputMouse = 0;
    internal const uint KeyEventFUnicode = 0x0004;
    internal const uint MouseEventFMove = 0x0001;
    internal const uint MouseEventFLeftDown = 0x0002;
    internal const uint MouseEventFLeftUp = 0x0004;
    internal const uint MouseEventFRightDown = 0x0008;
    internal const uint MouseEventFRightUp = 0x0010;
    internal const uint MouseEventFMiddleDown = 0x0020;
    internal const uint MouseEventFMiddleUp = 0x0040;
    internal const uint MouseEventFWheel = 0x0800;
    internal const uint MouseEventFHWheel = 0x1000;

    [DllImport("powrprof.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetSuspendState(
        [MarshalAs(UnmanagedType.Bool)] bool hibernate,
        [MarshalAs(UnmanagedType.Bool)] bool forceCritical,
        [MarshalAs(UnmanagedType.Bool)] bool disableWakeEvent);

    internal static bool SendMouse(params (uint Flags, int Dx, int Dy, int Data)[] events)
    {
        var inputs = events.Select(e => new Input
        {
            Type = InputMouse,
            Union = new InputUnion { Mouse = new MouseInput { Dx = e.Dx, Dy = e.Dy, MouseData = unchecked((uint)e.Data), DwFlags = e.Flags } }
        }).ToArray();
        return SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>()) == inputs.Length;
    }

    /// <summary>Types text as Unicode key events, so it works whatever the keyboard layout. Line breaks become Enter.</summary>
    internal static bool TypeUnicode(string text)
    {
        var inputs = new List<Input>(text.Length * 2);
        foreach (var ch in text.ReplaceLineEndings("\n"))
        {
            if (ch == '\n')
            {
                inputs.Add(CreateKeyInput(0x0D, keyUp: false));
                inputs.Add(CreateKeyInput(0x0D, keyUp: true));
                continue;
            }

            foreach (var up in new[] { 0u, KeyEventFKeyUp })
            {
                inputs.Add(new Input
                {
                    Type = InputKeyboard,
                    Union = new InputUnion { Keyboard = new KeyboardInput { WScan = ch, DwFlags = KeyEventFUnicode | up } }
                });
            }
        }

        var array = inputs.ToArray();
        return array.Length == 0 || SendInput((uint)array.Length, array, Marshal.SizeOf<Input>()) == array.Length;
    }

    internal static bool SendKeyChord(IReadOnlyList<ushort> modifiers, ushort key)
    {
        var inputs = new List<Input>(modifiers.Count * 2 + 2);

        foreach (var mod in modifiers)
        {
            inputs.Add(CreateKeyInput(mod, keyUp: false));
        }

        inputs.Add(CreateKeyInput(key, keyUp: false));
        inputs.Add(CreateKeyInput(key, keyUp: true));

        for (int i = modifiers.Count - 1; i >= 0; i--)
        {
            inputs.Add(CreateKeyInput(modifiers[i], keyUp: true));
        }

        var array = inputs.ToArray();
        var sent = SendInput((uint)array.Length, array, Marshal.SizeOf<Input>());
        return sent == array.Length;
    }

    private static Input CreateKeyInput(ushort vk, bool keyUp)
    {
        var flags = keyUp ? KeyEventFKeyUp : 0u;
        if (vk is >= 0x21 and <= 0x2E or VkLWin)
            flags |= KeyEventFExtendedKey;

        return new Input
        {
            Type = InputKeyboard,
            Union = new InputUnion
            {
                Keyboard = new KeyboardInput
                {
                    WVk = vk,
                    WScan = 0,
                    DwFlags = flags,
                    Time = 0,
                    DwExtraInfo = nint.Zero
                }
            }
        };
    }
}
