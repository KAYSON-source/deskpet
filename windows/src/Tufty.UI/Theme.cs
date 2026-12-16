using System.Windows;
using System.Windows.Media;
using Tufty.Core;

namespace Tufty.UI;

/// 一个会跟着浅色 / 深色变的颜色（和 Mac 版 DPColor 一样）。Light、Dark 是 0xRRGGBB；Alpha 是整体透明度
public readonly record struct DPColor(uint Light, uint Dark, double Alpha = 1)
{
    public Color Resolve(bool dark)
    {
        uint v = dark ? Dark : Light;
        return Color.FromArgb((byte)Math.Round(Alpha * 255), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    public DPColor Opacity(double a) => this with { Alpha = Alpha * a };

    /// 两种颜色按 t 混合（0 = a，1 = b；浅色、深色各混各的，透明度用 a 的）
    public static DPColor Mix(DPColor a, DPColor b, double t)
    {
        static uint M(uint x, uint y, double t)
        {
            uint C(int sh) => (uint)Math.Round(((x >> sh) & 0xFF) * (1 - t) + ((y >> sh) & 0xFF) * t) << sh;
            return C(16) | C(8) | C(0);
        }
        return new(M(a.Light, b.Light, t), M(a.Dark, b.Dark, t), a.Alpha);
    }
}

/// 字体风格：系统 / 衬线 / 圆体（Mac 的 Font.Design）
public enum FontDesign { Default, Serif, Rounded }

/// 一整套风格：颜色（浅色 / 深色）、标题和正文的字体风格、圆角大小。和 Mac 版 DPTheme 的值一模一样
public sealed record DPTheme(
    string Id,
    DPColor Canvas, DPColor Surface, DPColor Raised,
    DPColor Ink, DPColor Ink2, DPColor Ink3,
    DPColor Accent, DPColor AccentPressed, DPColor AccentText, DPColor OnAccent,
    DPColor Amber, DPColor Rose, DPColor Sage, DPColor Brick,
    FontDesign TitleDesign, FontDesign BodyDesign, double Roundness)
{
    public string Name => Text.One($"ui.theme.{Id}.name");
    public string Summary => Text.One($"ui.theme.{Id}.summary");
    /// 简介里讲配色的那一段（「米色纸面 + 陶土橙」）
    public string Palette => Summary.Split(" · ")[0];

    // 属性色大家共用（饱食永远是琥珀色、亲密永远是玫瑰色）
    static readonly DPColor Amber0 = new(0xD9973A, 0xE6AC55);
    static readonly DPColor Rose0 = new(0xD86F6F, 0xE68686);
    static readonly DPColor Sage0 = new(0x6F9A6B, 0x8DB489);
    static readonly DPColor Brick0 = new(0xB4483A, 0xE06E62);

    public static readonly DPTheme Clay = new("clay",
        new(0xF4EFE7, 0x1C1A17), new(0xFBF8F3, 0x282521), new(0xFFFFFF, 0x34302B),
        new(0x2B2621, 0xF3EDE5), new(0x6E645A, 0xB5AA9E), new(0x908579, 0x7F756B),
        new(0xB4583A, 0xE07F5C), new(0x9C4A2F, 0xC96A48), new(0xAC5231, 0xE07F5C), new(0xFFFFFF, 0x1C1A17),
        Amber0, Rose0, Sage0, Brick0, FontDesign.Serif, FontDesign.Default, 1);

    public static readonly DPTheme Candy = new("candy",
        new(0xFFF6EE, 0x1F1917), new(0xFFFCF8, 0x2B2320), new(0xFFFFFF, 0x372D29),
        new(0x3A2A24, 0xFBEDE6), new(0x7A6258, 0xC7AFA5), new(0x9A8479, 0x8C7A72),
        new(0xF2896A, 0xF29A7E), new(0xE9805F, 0xE0856A), new(0xB24E33, 0xF29A7E), new(0x3A2A24, 0x2A1D19),
        Amber0, Rose0, Sage0, Brick0, FontDesign.Rounded, FontDesign.Rounded, 1.25);

    public static readonly DPTheme Matcha = new("matcha",
        new(0xF3F2EA, 0x171A16), new(0xFAFAF5, 0x22261F), new(0xFFFFFF, 0x2D3229),
        new(0x252A22, 0xEAEFE5), new(0x5E6658, 0xAAB4A2), new(0x838B7C, 0x76806E),
        new(0x4F7B3D, 0x9CC487), new(0x426833, 0x88B072), new(0x46703A, 0x9CC487), new(0xFFFFFF, 0x171A16),
        Amber0, Rose0, new(0x5F8F8A, 0x86B8B2), Brick0, FontDesign.Rounded, FontDesign.Default, 1.1);

    public static readonly DPTheme Mist = new("mist",
        new(0xF1F3F6, 0x15181C), new(0xFAFBFC, 0x1F2329), new(0xFFFFFF, 0x2A2F36),
        new(0x1E2329, 0xECEFF3), new(0x5A636E, 0xA9B1BC), new(0x7E8792, 0x747D88),
        new(0x3F5FE0, 0x8AA2FF), new(0x334FC4, 0x7189F0), new(0x3A57CF, 0x8AA2FF), new(0xFFFFFF, 0x111522),
        Amber0, Rose0, Sage0, Brick0, FontDesign.Default, FontDesign.Default, 0.8);

    public static readonly DPTheme Sakura = new("sakura",
        new(0xFBF1F2, 0x1D1719), new(0xFFF9FA, 0x2A2125), new(0xFFFFFF, 0x352B30),
        new(0x33252A, 0xF8EAEE), new(0x735D64, 0xC5ABB3), new(0x958088, 0x8A767D),
        new(0xBF4569, 0xF08DAA), new(0xA63A5A, 0xDD7896), new(0xB2405F, 0xF08DAA), new(0xFFFFFF, 0x24161B),
        Amber0, new(0xC9707F, 0xE8909E), Sage0, Brick0, FontDesign.Rounded, FontDesign.Rounded, 1.25);

    /// 默认的排第一
    public static readonly IReadOnlyList<DPTheme> All = [Mist, Clay, Candy, Matcha, Sakura];
    public static DPTheme Default => Mist;

    /// 按 id 或名字找（认不出 → null）
    public static DPTheme? Named(string id) => All.FirstOrDefault(t => t.Id == id || t.Name == id);
}

/// 界面的设计基础（和 Mac 版 DP 一样）：所有页面只用这里的值，不在页面里写死颜色和尺寸。
/// 现在用的风格和浅色 / 深色是全局的：换了就整页重建（和 Mac 一样）
public static class DP
{
    public static DPTheme Theme { get; set; } = DPTheme.Default;
    /// 深色模式
    public static bool Dark { get; set; }

    public static Color C(DPColor c) => c.Resolve(Dark);
    public static SolidColorBrush B(DPColor c)
    {
        var b = new SolidColorBrush(C(c));
        b.Freeze();
        return b;
    }

    // 纸面
    public static DPColor Canvas => Theme.Canvas;
    public static DPColor Surface => Theme.Surface;
    public static DPColor Raised => Theme.Raised;
    /// 细分隔线 / 描边（深色：白 10%；浅色：正文色 10%）
    public static DPColor Hairline => Dark ? new DPColor(0xFFFFFF, 0xFFFFFF, 0.10) : Theme.Ink.Opacity(0.10);

    // 文字
    public static DPColor Ink => Theme.Ink;
    public static DPColor Ink2 => Theme.Ink2;
    public static DPColor Ink3 => Theme.Ink3;

    // 强调色
    public static DPColor Accent => Theme.Accent;
    public static DPColor AccentPressed => Theme.AccentPressed;
    public static DPColor AccentText => Theme.AccentText;
    public static DPColor AccentSoft => Theme.Accent.Opacity(Dark ? 0.18 : 0.12);
    public static DPColor OnAccent => Theme.OnAccent;

    // 属性 / 状态色
    public static DPColor Amber => Theme.Amber;
    public static DPColor Rose => Theme.Rose;
    public static DPColor Sage => Theme.Sage;
    public static DPColor Brick => Theme.Brick;

    /// 间距
    public static class Space
    {
        public const double XS = 4, S = 8, M = 12, L = 16, XL = 24, XXL = 32;
    }

    /// 圆角（乘上风格的圆角倍数）
    public static class Radius
    {
        /// 小标签
        public static double S => 8 * Theme.Roundness;
        /// 按钮、输入框、图标底
        public static double M => 12 * Theme.Roundness;
        /// 卡片
        public static double L => 18 * Theme.Roundness;
        /// 面板、窗口里的大块区域
        public static double XL => 26 * Theme.Roundness;
    }

    // 字号（和 Mac 一样的点数；Windows 上 1 点 = 1 个设备无关像素）
    public static TextStyle Display => Fonts.Title(26, FontWeights.SemiBold);
    public static TextStyle Title => Fonts.Title(19, FontWeights.SemiBold);
    public static TextStyle Name => Fonts.Title(15, FontWeights.SemiBold);
    public static TextStyle Headline => Fonts.Body(14, FontWeights.SemiBold);
    public static TextStyle BodyText => Fonts.Body(13);
    public static TextStyle Callout => Fonts.Body(12);
    public static TextStyle Caption => Fonts.Body(11, FontWeights.Medium);
    public static TextStyle Number => Fonts.Body(12, FontWeights.SemiBold, tabular: true);
}

/// 一种文字样式：字体、字号、粗细、数字等宽
public readonly record struct TextStyle(FontFamily Family, double Size, FontWeight Weight, bool Tabular = false);
