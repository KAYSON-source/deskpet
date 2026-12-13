namespace Tufty.UI;

/// Mac 的 SF Symbols 名字 → Windows 自带图标字体（Segoe Fluent Icons，Windows 10 是 Segoe MDL2 Assets）里的字。
/// 页面里照抄 Mac 的符号名，这里统一换。编号是对着字体出的图表一个个挑的（2026-12-14）
public static class Icons
{
    static readonly Dictionary<string, int> map = new()
    {
        ["gearshape"] = 0xE713,
        ["square.grid.2x2"] = 0xE8A9,
        ["plus"] = 0xE710,
        ["fork.knife"] = 0xED56,             // 没有刀叉：用一块披萨
        ["heart"] = 0xEB51,
        ["heart.fill"] = 0xEB52,
        ["face.smiling"] = 0xE76E,
        ["moon.fill"] = 0xE708,
        ["sun.max.fill"] = 0xE706,
        ["arrow.down.to.line"] = 0xE896,
        ["photo"] = 0xE91B,
        ["photo.badge.plus"] = 0xE91B,
        ["archivebox"] = 0xE7B8,
        ["archivebox.fill"] = 0xE7B8,
        ["eye"] = 0xE890,
        ["eye.slash.fill"] = 0xED1A,
        ["circle.fill"] = 0xE91F,
        ["rectangle.righthalf.inset.filled"] = 0xE90D,
        ["cursorarrow.motionlines"] = 0xE8B0,
        ["pawprint.fill"] = 0xE902,
        ["trash"] = 0xE74D,
        ["pencil"] = 0xE70F,
        ["checkmark"] = 0xE73E,
        ["xmark"] = 0xE711,
        ["play.fill"] = 0xE768,
        ["pause.fill"] = 0xE769,
        ["stop.fill"] = 0xE71A,
        ["forward.end.fill"] = 0xE893,
        ["square.and.arrow.up"] = 0xE72D,
        ["square.and.arrow.down"] = 0xE896,
        ["info.circle"] = 0xE946,
        ["exclamationmark.triangle"] = 0xE7BA,
        ["folder"] = 0xE8B7,
        ["person"] = 0xE77B,
        ["keyboard"] = 0xE765,
        ["calendar"] = 0xE787,
        ["timer"] = 0xE916,
        ["cpu"] = 0xE950,
        ["bubble.left"] = 0xE8BD,
        ["bell"] = 0xEA8F,
        ["sparkles"] = 0xE9A3,
        ["arrow.uturn.backward"] = 0xE7A7,
        ["arrow.uturn.forward"] = 0xE7A6,
        ["arrow.counterclockwise"] = 0xE72C,
        ["globe"] = 0xE774,
        ["paintpalette"] = 0xE790,
        ["speaker.wave.2"] = 0xE767,
        ["power"] = 0xE7E8,
        ["questionmark.circle"] = 0xE9CE,
        ["wand.and.stars"] = 0xE794,
        ["scissors"] = 0xE8C6,
        ["eraser"] = 0xE75C,
        ["paintbrush"] = 0xE771,
        ["mug"] = 0xEC32,
    };

    /// 找不到的符号名用爪印（不会空着）
    public static string Glyph(string symbol) => char.ConvertFromUtf32(map.TryGetValue(symbol, out var c) ? c : 0xE902);

    public static bool Has(string symbol) => map.ContainsKey(symbol);
}
