using System.Windows;
using System.Windows.Media;
using Tufty.Core;

namespace Tufty.UI;

/// 拼字体（和 Mac 版 DPFonts 一样的想法）：英文和数字用一种字体，中文、韩文接上同风格的字体。
/// 只用每台 Windows 都有的字体：
/// - 系统：Segoe UI（Windows 11 上是 Segoe UI Variable）+ 微软雅黑 + Malgun Gothic
/// - 衬线（陶土的标题）：Georgia + 宋体；韩文接 Batang（装了「韩文补充字体」才有，没有就用 Malgun Gothic）
/// - 圆体（奶糖、樱花、抹茶的标题）：Windows 没有自带的中文 / 韩文圆体，先和系统一样（W5 里另外定要不要带一个圆体）
public static class Fonts
{
    static readonly Dictionary<string, FontFamily> cache = [];

    /// 某种风格、某种语言用的字体（逗号分隔，WPF 按顺序找有这个字的字体）
    public static string FamilyName(FontDesign design, string language)
    {
        string latin = design == FontDesign.Serif ? "Georgia" : "Segoe UI Variable Text, Segoe UI";
        string cjk = design == FontDesign.Serif ? "SimSun" : "Microsoft YaHei UI";
        string korean = design == FontDesign.Serif ? "Batang, Malgun Gothic" : "Malgun Gothic";
        // 韩语界面：韩文字体排在中文前面（韩语里偶尔的汉字也用韩文字体的写法）
        return language == "ko" ? $"{latin}, {korean}, {cjk}" : $"{latin}, {cjk}, {korean}";
    }

    /// 换用别的字体（出字体对比图用；以后带了圆体也从这里接）：给某种风格一串字体名，null = 用上面的默认。
    /// 名字可以是系统字体，也可以是字体文件：「file:///C:/某文件夹/#字体名」
    public static Func<FontDesign, string, string?>? Override { get; set; }

    public static FontFamily Family(FontDesign design)
    {
        string name = Override?.Invoke(design, Text.Language) ?? FamilyName(design, Text.Language);
        if (!cache.TryGetValue(name, out var f)) cache[name] = f = new FontFamily(name);
        return f;
    }

    /// 标题字体：跟着风格的标题风格
    public static TextStyle Title(double size, FontWeight weight) => new(Family(DP.Theme.TitleDesign), size, weight);

    /// 正文字体
    public static TextStyle Body(double size, FontWeight? weight = null, bool tabular = false) =>
        new(Family(DP.Theme.BodyDesign), size, weight ?? FontWeights.Normal, tabular);
}
