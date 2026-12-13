using System.IO;
using System.Windows.Media.Imaging;
using Tufty.Core;
using Tufty.UI;

// 界面用的风格、深色、语言是全局的：这个测试集里的测试一个一个跑
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Tufty.UI.Tests;

/// WPF 的东西要在 STA 线程上跑；全局的风格 / 深色 / 语言在一个锁里改，测试之间不打架
static class Sta
{
    static readonly object gate = new();

    public static void Run(Action body)
    {
        Exception? error = null;
        var t = new Thread(() =>
        {
            lock (gate)
            {
                var (theme, dark, lang) = (DP.Theme, DP.Dark, Text.Language);
                try { body(); }
                catch (Exception e) { error = e; }
                finally { (DP.Theme, DP.Dark) = (theme, dark); Text.Use(lang); }
            }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (error != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }
}

/// Mac Tests/PetUITests/ContrastTests.swift 的移植：每套风格的文字和底色都要看得清（浅色、深色都测）
public class ContrastTests
{
    static double Luminance(uint hex)
    {
        static double Ch(uint v)
        {
            double c = v / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Ch((hex >> 16) & 0xFF) + 0.7152 * Ch((hex >> 8) & 0xFF) + 0.0722 * Ch(hex & 0xFF);
    }

    internal static double Contrast(uint a, uint b)
    {
        double l1 = Luminance(a), l2 = Luminance(b);
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }

    /// 文字和底色的组合：正文类要 4.5:1（WCAG AA），只做点缀的灰字要 3:1
    static readonly (string Name, Func<DPTheme, DPColor> Fg, Func<DPTheme, DPColor> Bg, double Min)[] pairs =
    [
        ("正文 / 纸面", t => t.Ink, t => t.Canvas, 7),
        ("正文 / 卡片", t => t.Ink, t => t.Surface, 7),
        ("次要文字 / 纸面", t => t.Ink2, t => t.Canvas, 4.5),
        ("次要文字 / 卡片", t => t.Ink2, t => t.Surface, 4.5),
        ("淡灰说明 / 纸面", t => t.Ink3, t => t.Canvas, 3),
        ("淡灰说明 / 卡片", t => t.Ink3, t => t.Surface, 3),
        ("主按钮文字 / 强调色", t => t.OnAccent, t => t.Accent, 4.5),
        ("主按钮文字 / 按下", t => t.OnAccent, t => t.AccentPressed, 4.5),
        ("文字按钮、图标 / 纸面", t => t.AccentText, t => t.Canvas, 4.5),
        ("文字按钮、图标 / 卡片", t => t.AccentText, t => t.Surface, 4.5),
        ("删除 / 卡片", t => t.Brick, t => t.Surface, 4.5),
        ("次要按钮文字 / 浮起", t => t.Ink, t => t.Raised, 7),
    ];

    public static IEnumerable<object[]> Cases() =>
        from t in DPTheme.All from i in Enumerable.Range(0, pairs.Length) select new object[] { t.Id, i };

    [Theory, MemberData(nameof(Cases))]
    public void TextIsReadable(string themeID, int pair)
    {
        var t = DPTheme.All.First(x => x.Id == themeID);
        var p = pairs[pair];
        double light = Contrast(p.Fg(t).Light, p.Bg(t).Light), dark = Contrast(p.Fg(t).Dark, p.Bg(t).Dark);
        Assert.True(light >= p.Min, $"{t.Id}：{p.Name} 浅色 {light:F2} < {p.Min}");
        Assert.True(dark >= p.Min, $"{t.Id}：{p.Name} 深色 {dark:F2} < {p.Min}");
    }

    /// 属性条的颜色彼此要分得清
    [Fact]
    public void StatColorsAreDistinct()
    {
        foreach (var t in DPTheme.All)
        {
            uint[] stats = [t.Amber.Light, t.Rose.Light, t.Sage.Light, t.Brick.Light];
            for (int i = 0; i < stats.Length; i++)
                for (int j = i + 1; j < stats.Length; j++)
                {
                    int d = new[] { 16, 8, 0 }.Sum(s => Math.Abs((int)((stats[i] >> s) & 0xFF) - (int)((stats[j] >> s) & 0xFF)));
                    Assert.True(d > 90, $"{t.Id}：颜色 {stats[i]:X6} 和 {stats[j]:X6} 太像");
                }
        }
    }
}

public class ThemeTests
{
    /// 和 Mac 的 Theme.swift 一一对上：顺序、默认、几个关键值（整张色表是照抄的，抽几个防手滑）
    [Fact]
    public void ThemesMatchTheMac()
    {
        Assert.Equal(["mist", "clay", "candy", "matcha", "sakura"], DPTheme.All.Select(t => t.Id));
        Assert.Equal("mist", DPTheme.Default.Id);
        Assert.Equal(0x3F5FE0u, DPTheme.Mist.Accent.Light);
        Assert.Equal(0xE07F5Cu, DPTheme.Clay.Accent.Dark);
        Assert.Equal(0x3A2A24u, DPTheme.Candy.OnAccent.Light);
        Assert.Equal(0x5F8F8Au, DPTheme.Matcha.Sage.Light);
        Assert.Equal(0xC9707Fu, DPTheme.Sakura.Rose.Light);
        Assert.Equal(FontDesign.Serif, DPTheme.Clay.TitleDesign);
        Assert.Equal(FontDesign.Default, DPTheme.Matcha.BodyDesign);
        Assert.Equal([0.8, 1, 1.25, 1.1, 1.25], DPTheme.All.Select(t => t.Roundness));
        // 每套都有名字和简介，三种语言都有
        foreach (var lang in Text.All)
            foreach (var t in DPTheme.All)
            {
                Assert.False(string.IsNullOrWhiteSpace(Text.OneIn(lang, $"ui.theme.{t.Id}.name")));
                Assert.Contains(" · ", Text.OneIn(lang, $"ui.theme.{t.Id}.summary"));
            }
    }

    /// 换风格：只有用户主动选的才通知 App 保存；认不出的风格 id 不会把界面弄坏（Mac themeStoreSwitchesAndNotifies）
    [Fact]
    public void ThemeStoreSwitchesAndNotifies() => Sta.Run(() =>
    {
        var store = new ThemeStore();
        var changed = new List<string>();
        int rebuilt = 0;
        store.Changed += t => changed.Add(t.Id);
        store.Rebuild += _ => rebuilt++;

        store.Load("sakura");                    // 启动时读设置：不算用户换了
        Assert.Equal("sakura", DP.Theme.Id);
        Assert.Equal("sakura", store.Theme.Id);
        Assert.Empty(changed);

        store.Select("matcha");
        Assert.Equal("matcha", DP.Theme.Id);
        Assert.Equal(["matcha"], changed);

        store.Select("matcha");                  // 选同一个：什么都不做
        store.Select("no-such-theme");           // 认不出：保持原样
        Assert.Equal(["matcha"], changed);
        Assert.Equal("matcha", DP.Theme.Id);
        Assert.Equal(2, rebuilt);

        store.Load("garbage");                   // 设置文件里是坏值：用默认风格
        Assert.Equal(DPTheme.Default.Id, DP.Theme.Id);
    });

    /// 「风格」菜单的字（Mac themeMenuListsAllThemesAndChecksCurrent 里文字那部分；菜单本身在 Tufty --self-test-actions 里查）
    [Fact]
    public void ThemeMenuNames() => Sta.Run(() =>
    {
        Text.Use("zh-Hans");
        Assert.Equal("风格", ThemeStore.MenuTitle);
        Assert.Equal(["雾蓝（默认）", "陶土", "奶糖", "抹茶", "樱花"], DPTheme.All.Select(ThemeStore.MenuName));
        foreach (var lang in Text.All)
        {
            Text.Use(lang);
            var names = DPTheme.All.Select(ThemeStore.MenuName).ToList();
            Assert.Equal(names.Count, names.Distinct().Count());
            Assert.Contains(DPTheme.Default.Name, names[0]);
            Assert.NotEqual(DPTheme.Default.Name, names[0]);      // 默认的那个多了标注
            Assert.All(names.Skip(1), n => Assert.Contains(n, DPTheme.All.Select(t => t.Name)));
        }
    });

    /// 字体跟着风格和语言：陶土的标题接宋体；韩语界面韩文字体排在中文前面
    [Fact]
    public void FontsFollowThemeAndLanguage()
    {
        Assert.Equal("Georgia, SimSun, Batang, Malgun Gothic", Fonts.FamilyName(FontDesign.Serif, "zh-Hans"));
        Assert.StartsWith("Georgia, Batang", Fonts.FamilyName(FontDesign.Serif, "ko"));
        Assert.Contains("Microsoft YaHei UI", Fonts.FamilyName(FontDesign.Default, "en"));
        string ko = Fonts.FamilyName(FontDesign.Default, "ko");
        Assert.True(ko.IndexOf("Malgun Gothic") < ko.IndexOf("Microsoft YaHei UI"));
    }

    /// 深色 / 浅色取到的是对的那一个值；描边是半透明的
    [Fact]
    public void ColorsResolveForLightAndDark() => Sta.Run(() =>
    {
        DP.Theme = DPTheme.Clay;
        DP.Dark = false;
        Assert.Equal(System.Windows.Media.Color.FromRgb(0xF4, 0xEF, 0xE7), DP.C(DP.Canvas));
        Assert.InRange(DP.C(DP.Hairline).A, 20, 30);
        DP.Dark = true;
        Assert.Equal(System.Windows.Media.Color.FromRgb(0x1C, 0x1A, 0x17), DP.C(DP.Canvas));
        Assert.Equal(System.Windows.Media.Colors.White with { A = 26 }, DP.C(DP.Hairline));
        Assert.Equal(8 * 1.25, (DP.Theme = DPTheme.Candy).Roundness * 8);
        Assert.Equal(10, DP.Radius.S);
    });
}

public class IconTests
{
    /// 页面里用到的符号名都有对应的 Windows 图标（找不到会退成爪印，看着像对的其实错了）
    [Fact]
    public void SymbolsUsedByComponentsAreMapped()
    {
        string[] used =
        [
            "gearshape", "plus", "fork.knife", "heart.fill", "face.smiling", "moon.fill", "arrow.down.to.line", "photo",
            "circle.fill", "rectangle.righthalf.inset.filled", "eye.slash.fill", "archivebox.fill", "cursorarrow.motionlines",
            "pawprint.fill", "eye",
        ];
        Assert.All(used, s => Assert.True(Icons.Has(s), s));
        // 每个编号都真的在系统图标字体里（Windows 11 的 Segoe Fluent Icons）
        var tf = new System.Windows.Media.Typeface("Segoe Fluent Icons");
        if (!tf.TryGetGlyphTypeface(out var g)) return;   // 没有这个字体的电脑（Windows 10）不查
        Assert.All(used.Where(s => Icons.Drawn(s) == null), s => Assert.True(g.CharacterToGlyphMap.ContainsKey(char.ConvertToUtf32(Icons.Glyph(s), 0)), s));
    }

    /// 自己画的刀叉：是线条（不是退成爪印的字），在 16 的格子里，跟着大小缩放
    [Fact]
    public void ForkKnifeIsDrawn() => Sta.Run(() =>
    {
        Assert.NotNull(Icons.Drawn("fork.knife"));
        var e = UI.Icon("fork.knife", 12, DP.Ink);
        var path = Assert.IsType<System.Windows.Shapes.Path>(e);
        Assert.Equal(12, path.Width);
        var b = path.Data.Bounds;
        Assert.True(b.Left >= 0 && b.Top >= 0 && b.Right <= 12 && b.Bottom <= 12, b.ToString());
        Assert.True(b.Width > 5 && b.Height > 9, b.ToString());
        Assert.Equal(12 / 16.0, path.StrokeThickness, 3);
    });
}

public class SnapshotTests
{
    /// 样板页三种语言 × 五种风格 × 浅色 / 深色都能画出来，画出来的不是空的，深色真的比浅色暗
    [Fact]
    public void SamplePageRendersInEveryCombination()
    {
        string dir = Path.Combine(Path.GetTempPath(), "tufty-ui-tests", Guid.NewGuid().ToString("N"));
        var files = Gallery.Sample(dir);
        Assert.Equal(Text.All.Length * DPTheme.All.Count * 3, files.Count);
        foreach (var lang in Text.All)
            foreach (var t in DPTheme.All)
            {
                double light = MeanLuma(Path.Combine(dir, $"sample-{lang}-{t.Id}-light.png"));
                double dark = MeanLuma(Path.Combine(dir, $"sample-{lang}-{t.Id}-dark.png"));
                Assert.True(light > 200, $"{lang} {t.Id} 浅色平均亮度 {light:F0}");
                Assert.True(dark < 60, $"{lang} {t.Id} 深色平均亮度 {dark:F0}");
            }
    }

    static double MeanLuma(string path)
    {
        var d = BitmapDecoder.Create(new Uri(path), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        var c = new FormatConvertedBitmap(d, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        int stride = c.PixelWidth * 4;
        var px = new byte[stride * c.PixelHeight];
        c.CopyPixels(px, stride, 0);
        double sum = 0;
        for (int i = 0; i < px.Length; i += 4) sum += 0.114 * px[i] + 0.587 * px[i + 1] + 0.299 * px[i + 2];
        return sum / (px.Length / 4);
    }
}
