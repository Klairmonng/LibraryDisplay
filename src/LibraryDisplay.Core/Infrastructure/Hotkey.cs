using System.Globalization;

namespace LibraryDisplay.Core.Infrastructure;

/// <summary>Modifier flags with the values Windows' RegisterHotKey expects.</summary>
[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 0x1,
    Ctrl = 0x2,
    Shift = 0x4,
    Win = 0x8,
}

/// <summary>A global shortcut such as "Ctrl+Alt+F": modifiers plus a Windows virtual-key code.</summary>
public sealed record Hotkey(HotkeyModifiers Modifiers, int VirtualKey, string Text)
{
    /// <summary>
    /// Parses "Ctrl+Alt+F", "ctrl + shift + f2", "Win+Space". Needs at least one modifier and exactly one key:
    /// a letter A–Z, a digit, F1–F24 or Space. Returns false for anything else.
    /// </summary>
    public static bool TryParse(string? text, out Hotkey hotkey)
    {
        hotkey = new Hotkey(HotkeyModifiers.None, 0, string.Empty);
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var modifiers = HotkeyModifiers.None;
        int? key = null;
        string? keyName = null;
        foreach (var raw in text.Split('+'))
        {
            var part = raw.Trim();
            if (part.Length == 0)
            {
                return false;
            }

            var modifier = ModifierOf(part);
            if (modifier != HotkeyModifiers.None)
            {
                modifiers |= modifier;
                continue;
            }

            if (key is not null || KeyOf(part) is not { } vk)
            {
                return false;
            }

            key = vk.Code;
            keyName = vk.Name;
        }

        if (key is null || modifiers == HotkeyModifiers.None)
        {
            return false;
        }

        var names = new List<string>();
        if (modifiers.HasFlag(HotkeyModifiers.Ctrl))
        {
            names.Add("Ctrl");
        }

        if (modifiers.HasFlag(HotkeyModifiers.Alt))
        {
            names.Add("Alt");
        }

        if (modifiers.HasFlag(HotkeyModifiers.Shift))
        {
            names.Add("Shift");
        }

        if (modifiers.HasFlag(HotkeyModifiers.Win))
        {
            names.Add("Win");
        }

        names.Add(keyName!);
        hotkey = new Hotkey(modifiers, key.Value, string.Join('+', names));
        return true;
    }

    private static HotkeyModifiers ModifierOf(string part) => part.ToUpperInvariant() switch
    {
        "CTRL" or "CONTROL" => HotkeyModifiers.Ctrl,
        "ALT" => HotkeyModifiers.Alt,
        "SHIFT" => HotkeyModifiers.Shift,
        "WIN" or "WINDOWS" => HotkeyModifiers.Win,
        _ => HotkeyModifiers.None,
    };

    private static (int Code, string Name)? KeyOf(string part)
    {
        var upper = part.ToUpperInvariant();
        if (upper.Length == 1 && upper[0] is >= 'A' and <= 'Z' or >= '0' and <= '9')
        {
            return (upper[0], upper); // VK_A..VK_Z and VK_0..VK_9 equal their ASCII codes
        }

        if (upper == "SPACE")
        {
            return (0x20, "Space");
        }

        if (upper.Length is 2 or 3 && upper[0] == 'F'
            && int.TryParse(upper.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= 24)
        {
            return (0x70 + n - 1, "F" + n.ToString(CultureInfo.InvariantCulture)); // VK_F1 = 0x70
        }

        return null;
    }
}
