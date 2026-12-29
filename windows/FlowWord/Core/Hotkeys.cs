namespace FlowWord.Core;

// 快捷键的设置、录制、显示和系统注册共用同一份键名表。
internal static class Hotkeys
{
    private static readonly Dictionary<uint, string> Names = new()
    {
        [0x08] = "Backspace", [0x09] = "Tab", [0x0D] = "Enter", [0x13] = "Pause", [0x14] = "CapsLock",
        [0x1B] = "Esc", [0x20] = "Space", [0x21] = "PageUp", [0x22] = "PageDown", [0x23] = "End", [0x24] = "Home",
        [0x25] = "Left", [0x26] = "Up", [0x27] = "Right", [0x28] = "Down", [0x2C] = "PrintScreen",
        [0x2D] = "Insert", [0x2E] = "Delete", [0x5D] = "Apps", [0x6A] = "NumMult", [0x6B] = "NumAdd",
        [0x6D] = "NumSub", [0x6E] = "NumDec", [0x6F] = "NumDiv", [0x90] = "NumLock", [0x91] = "ScrollLock",
        [0xAD] = "VolumeMute", [0xAE] = "VolumeDown", [0xAF] = "VolumeUp", [0xB0] = "MediaNextTrack",
        [0xB1] = "MediaPreviousTrack", [0xB2] = "MediaStop", [0xB3] = "MediaPlayPause",
        [0xBA] = ";", [0xBB] = "=", [0xBC] = ",", [0xBD] = "-", [0xBE] = ".", [0xBF] = "/",
        [0xC0] = "`", [0xDB] = "[", [0xDC] = "\\", [0xDD] = "]", [0xDE] = "'",
    };
    private static readonly Dictionary<string, uint> Codes = new(StringComparer.OrdinalIgnoreCase);

    static Hotkeys()
    {
        for (uint k = '0'; k <= '9'; k++) Names[k] = ((char)k).ToString();
        for (uint k = 'A'; k <= 'Z'; k++) Names[k] = ((char)k).ToString();
        for (uint k = 0; k < 24; k++) Names[0x70 + k] = $"F{k + 1}";
        for (uint k = 0; k < 10; k++) { Names[0x60 + k] = $"Num{k}"; Codes[$"NumPad{k}"] = 0x60 + k; }
        foreach (var (code, name) in Names) Codes[name] = code;
        Codes["Return"] = 0x0D; Codes["Escape"] = 0x1B; Codes["Del"] = 0x2E; Codes["Ins"] = 0x2D;
        Codes["PgUp"] = 0x21; Codes["PgDn"] = 0x22; Codes["空格"] = 0x20; Codes["回车"] = 0x0D;
    }

    public static bool IsModifier(uint key) => key is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C or >= 0xA0 and <= 0xA5;

    public static bool TryParse(string accelerator, out uint modifiers, out uint key)
    {
        modifiers = 0; key = 0;
        foreach (var part in (accelerator ?? "").Split('+', StringSplitOptions.TrimEntries))
        {
            uint flag = part.ToUpperInvariant() switch
            {
                "CONTROL" or "CTRL" or "COMMANDORCONTROL" or "CMDORCTRL" => Win32.MOD_CONTROL,
                "ALT" or "OPTION" => Win32.MOD_ALT,
                "SHIFT" => Win32.MOD_SHIFT,
                "SUPER" or "META" or "WIN" or "WINDOWS" => Win32.MOD_WIN,
                _ => 0,
            };
            if (flag != 0)
            {
                if ((modifiers & flag) != 0) return false;
                modifiers |= flag;
            }
            else if (key != 0 || !Codes.TryGetValue(part, out key)) return false;
        }
        return key != 0;
    }

    public static string Format(uint modifiers, uint key)
    {
        if (!Names.TryGetValue(key, out var name)) return "";
        var parts = new List<string>();
        if ((modifiers & Win32.MOD_CONTROL) != 0) parts.Add("Control");
        if ((modifiers & Win32.MOD_ALT) != 0) parts.Add("Alt");
        if ((modifiers & Win32.MOD_SHIFT) != 0) parts.Add("Shift");
        if ((modifiers & Win32.MOD_WIN) != 0) parts.Add("Win");
        parts.Add(name);
        return string.Join("+", parts);
    }

    public static string Normalize(string shortcut)
    {
        if (!TryParse(shortcut, out var modifiers, out var key))
            throw new InvalidOperationException("请使用一个主键，可加 Ctrl、Alt、Shift 或 Win，例如 F1、Shift + F8。");
        return Format(modifiers, key);
    }

    // 普通输入键作为全局热键会影响其他应用。功能键和媒体键可直接设置。
    public static bool NeedsConsent(string shortcut) => TryParse(shortcut, out var mods, out var key) &&
        (mods & (Win32.MOD_CONTROL | Win32.MOD_ALT | Win32.MOD_WIN)) == 0 &&
        key is not (>= 0x70 and <= 0x87 or >= 0xAD and <= 0xB3);

    public static string[] Display(string accelerator)
    {
        if (string.IsNullOrEmpty(accelerator)) return ["未设置"];
        var value = TryParse(accelerator, out var mods, out var key) ? Format(mods, key) : accelerator;
        return value.Split('+', StringSplitOptions.RemoveEmptyEntries).Select(part => part == "Control" ? "Ctrl" : part).ToArray();
    }

    public static string Label(string shortcut) => string.Join(" + ", Display(shortcut));
}
