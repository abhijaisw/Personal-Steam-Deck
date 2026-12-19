namespace PersonalDeck.Desktop.Executors;

public sealed record ParsedShortcut(IReadOnlyList<ushort> Modifiers, ushort PrimaryKey);

public static class KeyboardShortcutParser
{
    private static readonly Dictionary<string, ushort> KeyMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CTRL"] = Win32NativeMethods.VkControl,
        ["CONTROL"] = Win32NativeMethods.VkControl,
        ["ALT"] = Win32NativeMethods.VkMenu,
        ["SHIFT"] = Win32NativeMethods.VkShift,
        ["WIN"] = Win32NativeMethods.VkLWin,
        ["LWIN"] = Win32NativeMethods.VkLWin,

        ["SPACE"] = 0x20,
        ["ENTER"] = 0x0D,
        ["RETURN"] = 0x0D,
        ["TAB"] = 0x09,
        ["ESC"] = 0x1B,
        ["ESCAPE"] = 0x1B,
        ["BACKSPACE"] = 0x08,
        ["DELETE"] = 0x2E,
        ["DEL"] = 0x2E,
        ["HOME"] = 0x24,
        ["END"] = 0x23,
        ["PGUP"] = 0x21,
        ["PGDN"] = 0x22,
        ["LEFT"] = 0x25,
        ["UP"] = 0x26,
        ["RIGHT"] = 0x27,
        ["DOWN"] = 0x28,
        ["PRINTSCREEN"] = 0x2C,

        ["F1"] = 0x70, ["F2"] = 0x71, ["F3"] = 0x72, ["F4"] = 0x73,
        ["F5"] = 0x74, ["F6"] = 0x75, ["F7"] = 0x76, ["F8"] = 0x77,
        ["F9"] = 0x78, ["F10"] = 0x79, ["F11"] = 0x7A, ["F12"] = 0x7B
    };

    public static bool TryParse(string? spec, out ParsedShortcut? shortcut, out string? error)
    {
        shortcut = null;
        error = null;

        if (string.IsNullOrWhiteSpace(spec))
        {
            error = "Shortcut specification cannot be empty.";
            return false;
        }

        var parts = spec.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length is 0 or > 5)
        {
            error = "Shortcut must have between 1 and 5 key tokens.";
            return false;
        }

        var modifiers = new List<ushort>();
        ushort? primary = null;

        for (int i = 0; i < parts.Length; i++)
        {
            var token = parts[i];
            if (!TryResolveVk(token, out var vk))
            {
                error = $"Unknown key token '{token}'.";
                return false;
            }

            var isModifier = vk is Win32NativeMethods.VkControl or Win32NativeMethods.VkMenu or Win32NativeMethods.VkShift or Win32NativeMethods.VkLWin;
            if (i < parts.Length - 1)
            {
                if (!isModifier)
                {
                    error = $"Non-modifier key '{token}' must be the final key in the chord.";
                    return false;
                }

                if (!modifiers.Contains(vk))
                    modifiers.Add(vk);
            }
            else
            {
                if (isModifier)
                {
                    error = "Shortcut must end with a non-modifier primary key.";
                    return false;
                }

                primary = vk;
            }
        }

        if (primary is null)
        {
            error = "Missing primary key.";
            return false;
        }

        shortcut = new ParsedShortcut(modifiers, primary.Value);
        return true;
    }

    private static bool TryResolveVk(string token, out ushort vk)
    {
        if (KeyMap.TryGetValue(token, out vk))
            return true;

        if (token.Length == 1)
        {
            var ch = char.ToUpperInvariant(token[0]);
            if (ch is >= 'A' and <= 'Z' or >= '0' and <= '9')
            {
                vk = ch;
                return true;
            }
        }

        vk = 0;
        return false;
    }
}
