namespace Tufty.Core;

/// 全局快捷键在 Windows 上怎么按。存档里是 Mac 的格式（HotKeySpec：Mac 的按键编号 + ⌃⌥⇧⌘），两边能互读：
/// ⌃ = Ctrl，⌥ = Alt，⇧ = Shift，⌘ = Win 键。按键用存下的键帽文字（"H"、"F5"……）找 Windows 的按键编号
public static class WinHotKey
{
    /// Windows 上「隐藏 / 显示全部桌宠」的默认键：Win+Alt+H（2026-12-13 定）。
    /// Mac 的默认 ⌃⌥P 到这边是 Ctrl+Alt+P：Ctrl+Alt 在有些键盘上等于 AltGr（打字用），而且常被别的程序占着。
    /// Mac 的按键编号：H = 4
    public static readonly HotKeySpec HidePetsDefault = new(4, "H", Option: true, Command: true);

    /// 设置里记的快捷键在 Windows 上实际用哪个：还是 Mac 的默认值（没改过，或者设置是空的）就换成 Windows 的默认值
    public static HotKeySpec Effective(HotKeySpec s) => s == HotKeySpec.HidePetsDefault ? HidePetsDefault : s;

    // RegisterHotKey 的修饰键
    public const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_WIN = 0x8, MOD_NOREPEAT = 0x4000;

    /// 换成 RegisterHotKey 要的（修饰键, 按键编号）。这个键 Windows 上对应不上 → null
    public static (uint Mods, uint Vk)? ToWin32(HotKeySpec s)
    {
        if (Vk(s.Key) is not uint vk) return null;
        uint mods = MOD_NOREPEAT;
        if (s.Control) mods |= MOD_CONTROL;
        if (s.Option) mods |= MOD_ALT;
        if (s.Shift) mods |= MOD_SHIFT;
        if (s.Command) mods |= MOD_WIN;
        return (mods, vk);
    }

    /// 键帽文字 → Windows 的按键编号（字母、数字、F1–F20、空格、方向键）
    public static uint? Vk(string key)
    {
        string k = key.Trim().ToUpperInvariant();
        if (k.Length == 1 && k[0] is >= 'A' and <= 'Z' or >= '0' and <= '9') return k[0];
        if (k.Length is 2 or 3 && k[0] == 'F' && int.TryParse(k[1..], out int f) && f is >= 1 and <= 20) return (uint)(0x70 + f - 1);
        return k switch
        {
            "空格" or "SPACE" or "␣" => 0x20,
            "←" => 0x25, "↑" => 0x26, "→" => 0x27, "↓" => 0x28,
            _ => null,
        };
    }

    /// 键帽（Windows 的写法）：Win、Ctrl、Alt、Shift，最后是键
    public static List<string> Caps(HotKeySpec s)
    {
        var parts = new List<string>();
        if (s.Command) parts.Add("Win");
        if (s.Control) parts.Add("Ctrl");
        if (s.Option) parts.Add("Alt");
        if (s.Shift) parts.Add("Shift");
        parts.Add(KeyName(s.Key));
        return parts;
    }

    /// 给人看的（Windows 的写法）：Win+Ctrl+Alt+Shift+键
    public static string Display(HotKeySpec s) => string.Join("+", Caps(s));

    /// 键帽上写什么（存档里空格键记成「空格」，和 Mac 一样；显示时按语言）
    public static string KeyName(string key) => key is "空格" or "SPACE" or "␣" ? Text.One("win.hotKey.space") : key;

    /// 为什么不能用（null = 能用）。至少要有 Ctrl、Alt 或 Win；只加 Alt 会和程序菜单冲突，只加 Win 多半是系统的，只加 Ctrl 的常用键也不行
    public static string? Problem(HotKeySpec s)
    {
        if (Vk(s.Key) == null) return Text.One("win.hotKey.problem.key");
        if (!(s.Control || s.Option || s.Command))
            return Text.One(s.Shift ? "win.hotKey.problem.shiftOnly" : "win.hotKey.problem.noModifier");
        string shown = Display(s);
        if (s.Option && !s.Control && !s.Command) return Text.One("win.hotKey.problem.altOnly", ("快捷键", shown));
        if (s.Command && !s.Control && !s.Option) return Text.One("win.hotKey.problem.winOnly", ("快捷键", shown));
        if (s.Control && !s.Option && !s.Command && s.Key.Trim().ToUpperInvariant() is { Length: 1 } k && CommonCtrlKeys.Contains(k))
            return Text.One("win.hotKey.problem.common", ("快捷键", shown));
        return null;
    }

    /// Ctrl+这些键各个程序都在用（复制、粘贴、保存、查找……）
    static readonly HashSet<string> CommonCtrlKeys = ["A", "C", "V", "X", "Z", "Y", "S", "N", "O", "P", "F", "W", "T", "R", "H", "Q", "B", "I", "U", "E", "D", "L", "G", "K", "M"];

    /// 键帽文字 → Mac 的按键编号（存档用 Mac 的格式，两边能互读）。认不出的 → null
    public static int? MacKeyCode(string key)
    {
        string k = key.Trim().ToUpperInvariant();
        if (MacCodes.TryGetValue(k, out int c)) return c;
        if (k.Length is 2 or 3 && k[0] == 'F' && int.TryParse(k[1..], out int f) && f is >= 1 and <= 20) return MacFKeys[f - 1];
        return null;
    }

    static readonly Dictionary<string, int> MacCodes = new()
    {
        ["A"] = 0, ["S"] = 1, ["D"] = 2, ["F"] = 3, ["H"] = 4, ["G"] = 5, ["Z"] = 6, ["X"] = 7, ["C"] = 8, ["V"] = 9,
        ["B"] = 11, ["Q"] = 12, ["W"] = 13, ["E"] = 14, ["R"] = 15, ["Y"] = 16, ["T"] = 17,
        ["1"] = 18, ["2"] = 19, ["3"] = 20, ["4"] = 21, ["6"] = 22, ["5"] = 23, ["9"] = 25, ["7"] = 26, ["8"] = 28, ["0"] = 29,
        ["O"] = 31, ["U"] = 32, ["I"] = 34, ["P"] = 35, ["L"] = 37, ["J"] = 38, ["K"] = 40, ["N"] = 45, ["M"] = 46,
        ["空格"] = 49, ["←"] = 123, ["→"] = 124, ["↓"] = 125, ["↑"] = 126,
    };

    static readonly int[] MacFKeys = [122, 120, 99, 118, 96, 97, 98, 100, 101, 109, 103, 111, 105, 107, 113, 106, 64, 79, 80, 90];

    /// 按下的键（键帽文字）+ 修饰键 → 存档用的 HotKeySpec。键认不出 → null
    public static HotKeySpec? Spec(string key, bool ctrl, bool alt, bool shift, bool win) =>
        MacKeyCode(key) is int code ? new HotKeySpec(code, key, Control: ctrl, Option: alt, Shift: shift, Command: win) : null;
}
