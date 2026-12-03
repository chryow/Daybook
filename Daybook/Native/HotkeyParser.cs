namespace Daybook.Native;

internal static class HotkeyParser
{
    public static bool TryParse(string? shortcut, out uint modifiers, out uint virtualKey)
    {
        modifiers = Win32.MOD_NOREPEAT;
        virtualKey = 0;

        if (string.IsNullOrWhiteSpace(shortcut))
        {
            return false;
        }

        string[] parts = shortcut.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length < 2)
        {
            return false;
        }

        for (int i = 0; i < parts.Length - 1; i++)
        {
            string mod = parts[i].ToUpperInvariant();
            switch (mod)
            {
                case "CTRL" or "CONTROL":
                    modifiers |= Win32.MOD_CONTROL;
                    break;
                case "ALT":
                    modifiers |= Win32.MOD_ALT;
                    break;
                case "SHIFT":
                    modifiers |= Win32.MOD_SHIFT;
                    break;
                case "WIN" or "SUPER":
                    modifiers |= Win32.MOD_WIN;
                    break;
                default:
                    return false;
            }
        }

        if ((modifiers & ~Win32.MOD_NOREPEAT) == 0)
        {
            return false;
        }

        string keyToken = parts[^1].Trim();
        if (keyToken.Length == 1 && char.IsLetterOrDigit(keyToken[0]))
        {
            virtualKey = char.ToUpperInvariant(keyToken[0]);
            return true;
        }

        if (Enum.TryParse<Keys>(keyToken, ignoreCase: true, out Keys parsedKey) && parsedKey != Keys.None)
        {
            virtualKey = (uint)(parsedKey & Keys.KeyCode);
            return virtualKey != 0;
        }

        return false;
    }
}
