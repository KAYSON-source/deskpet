using Tufty.Core;

namespace Tufty.Stage;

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

    /// 给人看的（Windows 的写法）：Win+Ctrl+Alt+Shift+键
    public static string Display(HotKeySpec s)
    {
        var parts = new List<string>();
        if (s.Command) parts.Add("Win");
        if (s.Control) parts.Add("Ctrl");
        if (s.Option) parts.Add("Alt");
        if (s.Shift) parts.Add("Shift");
        parts.Add(s.Key);
        return string.Join("+", parts);
    }
}
