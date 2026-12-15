namespace Tufty.UI;

/// Mac 的 SF Symbols 名字 → Windows 自带图标字体（Segoe Fluent Icons，Windows 10 是 Segoe MDL2 Assets）里的字。
/// 页面里照抄 Mac 的符号名，这里统一换。编号是对着字体出的图表一个个挑的（2026-12-14）
public static class Icons
{
    static readonly Dictionary<string, int> map = new()
    {
        ["star.fill"] = 0xE735,
        ["lightbulb"] = 0xE82F,
        // 设置页（W5.5）：电脑联动、行为、通用
        ["thermometer.sun.fill"] = 0xE9CA,
        ["battery.25percent"] = 0xEBA2,
        ["gamecontroller.fill"] = 0xE7FC,
        ["doc.on.doc.fill"] = 0xE8C8,
        ["camera.viewfinder"] = 0xE722,
        ["arrow.down.circle.fill"] = 0xE896,
        ["calendar.badge.clock"] = 0xE787,
        ["keyboard.fill"] = 0xE765,
        ["arrow.right.to.line"] = 0xE90D,
        ["macwindow"] = 0xE737,
        ["bell.fill"] = 0xEA8F,
        ["folder.fill"] = 0xE8B7,
        ["stethoscope"] = 0xE95E,
        ["arrow.up.left.and.arrow.down.right"] = 0xE1D9,
        ["checkmark.circle.fill"] = 0xEC61,
        ["exclamationmark.circle"] = 0xE783,
        ["exclamationmark.triangle.fill"] = 0xE7BA,
        ["photo.on.rectangle.angled"] = 0xEB9F,
        ["person.2"] = 0xE716,
        ["figure.stand"] = 0xE77B,
        ["lock.fill"] = 0xE72E,
        ["face.dashed"] = 0xE76E,
        ["minus"] = 0xE738,
        ["eraser.fill"] = 0xE75C,
        ["paintbrush.pointed.fill"] = 0xE771,
        ["chevron.left"] = 0xE76B,
        ["chevron.right"] = 0xE76C,
        ["chevron.down"] = 0xE70D,
        ["tray.and.arrow.down"] = 0xE896,
        ["bolt.fill"] = 0xE945,
        ["moon.zzz.fill"] = 0xE708,
        ["eye.fill"] = 0xE890,
        ["gearshape"] = 0xE713,
        ["square.grid.2x2"] = 0xE8A9,
        ["plus"] = 0xE710,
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
        ["arrow.right"] = 0xE72A,
        ["zzz"] = 0xE708,
        ["doc.on.doc"] = 0xE8C8,
        ["lock"] = 0xE72E,
        ["person.crop.circle.badge.questionmark"] = 0xE77B,
        ["cup.and.saucer.fill"] = 0xEC32,
        ["moon.stars.fill"] = 0xE823,
        ["hand.point.up.left.fill"] = 0xE815,
        ["hand.draw.fill"] = 0xE7C2,
        ["doc.fill"] = 0xE8A5,
        ["wifi"] = 0xE701,
        ["speaker.wave.2.fill"] = 0xE767,
        ["battery.75percent.fill"] = 0xE857,
        ["chevron.up"] = 0xE70E,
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
        // 会说话（W7.3）
        ["text.bubble.fill"] = 0xE8BD,
        ["text.bubble"] = 0xE8F2,
        ["sparkle"] = 0xE9A3,
        ["doc.text.magnifyingglass"] = 0xE721,
        ["book.closed.fill"] = 0xE8F1,
        ["play.circle.fill"] = 0xE768,
        ["key.fill"] = 0xE8D7,
        ["chart.bar.fill"] = 0xE9D2,
        ["xmark.circle.fill"] = 0xEB90,
        ["paperplane.fill"] = 0xE725,
        ["testtube.2"] = 0xEBE8,
    };

    /// 系统图标字体里没有的，自己画（16 × 16 的格子里的线条，和 Segoe Fluent Icons 一样 1 像素粗、圆头）。
    /// 值：路径（WPF 的路径写法）、线宽（在 16 的格子里）
    static readonly Dictionary<string, (string Path, double Stroke)> drawn = new()
    {
        // 刀叉（Mac 的 fork.knife；系统字体里没有，原来用一块披萨，小了像个三角箭头）：左边叉子三个齿 + 弯底 + 柄，右边刀身 + 柄。
        // 2026-12-14 和披萨、加粗版在 9–24 号、属性条、快捷方块里比过（TuftyProto --icon-lab），这个粗细和旁边的系统图标一样
        // 叶子（随和；系统字体里没有）：一片叶子 + 叶脉
        ["leaf.fill"] = ("M2.8,13.2 C2.8,6.4 6.6,2.6 13.4,2.6 C13.4,9.4 9.6,13.2 2.8,13.2 Z M2.8,13.2 L9.5,6.5", 1),
        // 皇冠（傲娇；系统字体里没有）：三个尖 + 底边
        ["crown.fill"] = ("M2.6,11.6 L1.8,4.8 L5.4,7.6 L8,2.8 L10.6,7.6 L14.2,4.8 L13.4,11.6 Z M3,14 H13", 1),
        ["fork.knife"] = ("M3.5,1.5 V5.5 Q3.5,8 5.5,8 Q7.5,8 7.5,5.5 V1.5 M5.5,1.5 V5.5 M5.5,8 V14.5 " +
                          "M12,14.5 V9.5 M12,1.5 C10.2,2.8 9.8,6.5 10.2,9.5 H12 Z", 1),
    };

    /// 自己画的图标（没有 → null）
    public static (string Path, double Stroke)? Drawn(string symbol) => drawn.TryGetValue(symbol, out var d) ? d : null;

    /// 找不到的符号名用爪印（不会空着）
    public static string Glyph(string symbol) => char.ConvertFromUtf32(map.TryGetValue(symbol, out var c) ? c
        : symbol.StartsWith("U+") && int.TryParse(symbol[2..], System.Globalization.NumberStyles.HexNumber, null, out int u) ? u   // 挑图标用（--icon-lab U+E735）
        : 0xE902);

    public static bool Has(string symbol) => map.ContainsKey(symbol) || drawn.ContainsKey(symbol);
}
