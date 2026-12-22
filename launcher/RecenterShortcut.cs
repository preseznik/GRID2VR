namespace GRID2VR;

internal enum ShortcutPress { Accept, Cancel, Wait, Reserved }

// Keys are Windows virtual key codes; modifiers add Ctrl 1, Alt 2 and Shift 4.
internal static class RecenterShortcut
{
    // One key press while the launcher waits for a new shortcut.
    public static ShortcutPress Read(int key, int modifiers) => key switch
    {
        0x1B => ShortcutPress.Cancel, // Escape
        0x10 or 0x11 or 0x12 or 0x5B or 0x5C => ShortcutPress.Wait, // Shift, Ctrl, Alt or Windows alone: the shortcut's key follows.
        _ => Valid(key, modifiers) ? ShortcutPress.Accept : ShortcutPress.Reserved
    };
    public static bool ValidKey(int key) => key is >= 48 and <= 90 or >= 96 and <= 135 or 8 or 9 or 13 or 19 or 32 or >= 33 and <= 40 or 45 or 46;
    public static bool Valid(int key, int modifiers) => ValidKey(key) && modifiers is >= 0 and <= 7 &&
        !((modifiers & 2) != 0 && key is 9 or 115) && !(key == 46 && (modifiers & 3) == 3);
    public static string Label(int key, int modifiers) =>
        ((modifiers & 1) != 0 ? "Ctrl+" : "") + ((modifiers & 2) != 0 ? "Alt+" : "") +
        ((modifiers & 4) != 0 ? "Shift+" : "") + ((Keys)key).ToString();
}
