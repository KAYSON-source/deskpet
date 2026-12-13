using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Tufty.Core;

namespace Tufty.UI;

/// 字体对比（开发用）：同一块界面换几种字体并排出图，挑圆体 / 衬线体用
public static class FontLab
{
    /// 一个候选：显示的名字、圆体（或衬线）用的字体串（null = 现在的默认）
    public sealed record Candidate(string Label, string? Families);

    public sealed record Sheet(string Name, string Language, DPTheme Theme, FontDesign Design, Candidate[] Candidates);

    static string F(string dir, string sub, string family) => $"file:///{Path.Combine(dir, sub).Replace('\\', '/')}/#{family}";

    /// fontsDir = 下载的字体放在哪（每种字体一个子文件夹）
    public static Sheet[] Sheets(string fontsDir)
    {
        string rhrCN = F(fontsDir, "rhr-cn", "Resource Han Rounded CN");
        string rhrKR = F(fontsDir, "rhr-kr", "Resource Han Rounded KR");
        string gowun = F(fontsDir, "gowundodum", "Gowun Dodum");
        string mplus = F(fontsDir, "mplus", "M PLUS Rounded 1c");
        string varela = F(fontsDir, "varela", "Varela Round");
        string shsCN = F(fontsDir, "shs-cn", "Source Han Serif CN");
        string shsKR = F(fontsDir, "shs-kr", "Source Han Serif KR");
        return
        [
            new("rounded-zh", "zh-Hans", DPTheme.Candy, FontDesign.Rounded,
            [
                new("A 现在：微软雅黑（不是圆体）", null),
                new("B 思源圆体（英文也用它的）", $"{rhrCN}, Microsoft YaHei UI"),
                new("C 英文 M+ 圆体 + 中文思源圆体", $"{mplus}, {rhrCN}, Microsoft YaHei UI"),
                new("D 英文 Varela Round + 中文思源圆体", $"{varela}, {rhrCN}, Microsoft YaHei UI"),
            ]),
            new("rounded-ko", "ko", DPTheme.Candy, FontDesign.Rounded,
            [
                new("A 지금: Malgun Gothic", null),
                new("B Resource Han Rounded KR", $"{rhrKR}, Malgun Gothic"),
                new("C M+ Rounded + Resource Han Rounded KR", $"{mplus}, {rhrKR}, Malgun Gothic"),
                new("D Gowun Dodum", $"{gowun}, Malgun Gothic"),
            ]),
            new("rounded-en", "en", DPTheme.Candy, FontDesign.Rounded,
            [
                new("A Now: Segoe UI", null),
                new("B Resource Han Rounded", $"{rhrCN}, Segoe UI"),
                new("C M+ Rounded 1c", $"{mplus}, Segoe UI"),
                new("D Varela Round", $"{varela}, Segoe UI"),
            ]),
            new("serif-zh", "zh-Hans", DPTheme.Clay, FontDesign.Serif,
            [
                new("A 现在：Georgia + 宋体", null),
                new("B Georgia + 思源宋体 Source Han Serif", $"Georgia, {shsCN}, SimSun"),
            ]),
            new("serif-ko", "ko", DPTheme.Clay, FontDesign.Serif,
            [
                new("A 지금: Georgia + Batang", null),
                new("B Georgia + Source Han Serif KR", $"Georgia, {shsKR}, Batang"),
            ]),
        ];
    }

    /// 每张对比图一张 PNG（浅色上一排、深色下一排）。返回写出的文件
    public static List<string> Render(string outDir, string fontsDir)
    {
        var files = new List<string>();
        Exception? error = null;
        var t = new Thread(() =>
        {
            string lang0 = Text.Language;
            var (theme0, dark0, over0) = (DP.Theme, DP.Dark, Fonts.Override);
            try
            {
                foreach (var sheet in Sheets(fontsDir))
                {
                    Text.Use(sheet.Language);
                    DP.Theme = sheet.Theme;
                    var rows = new List<System.Windows.Media.Imaging.BitmapSource>();
                    foreach (bool dark in new[] { false, true })
                    {
                        DP.Dark = dark;
                        var row = new StackPanel { Orientation = Orientation.Horizontal };
                        foreach (var c in sheet.Candidates)
                        {
                            Fonts.Override = (d, _) => d == sheet.Design ? c.Families : null;
                            row.Children.Add(Column(c.Label));
                        }
                        Fonts.Override = null;
                        rows.Add(Snapshot.Render(Snapshot.OnCanvas(row, DP.Space.XL), sheet.Candidates.Length * (340 + DP.Space.XL) + DP.Space.XL, 2));
                    }
                    string f = Path.Combine(outDir, $"fonts-{sheet.Name}.png");
                    Snapshot.Save(Stack(rows), f);
                    files.Add(f);
                }
            }
            catch (Exception e) { error = e; }
            finally
            {
                Text.Use(lang0);
                (DP.Theme, DP.Dark, Fonts.Override) = (theme0, dark0, over0);
            }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (error != null) throw new InvalidOperationException("字体对比出图失败", error);
        return files;
    }

    static FrameworkElement Column(string label)
    {
        var sp = new StackPanel { Width = 340, Margin = new Thickness(0, 0, DP.Space.XL, 0) };
        // 候选的名字用固定的字体写，不跟着换
        sp.Children.Add(new TextBlock
        {
            Text = label, FontSize = 15, FontWeight = FontWeights.SemiBold,
            FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI, Malgun Gothic"),
            Foreground = DP.B(DP.AccentText), Margin = new Thickness(0, 0, 0, DP.Space.M),
        });
        var big = UI.Label(Text.One("panel.header.pets"), DP.Display, DP.Ink);
        sp.Children.Add(big);
        var sub = UI.Label(DP.Theme.Summary, DP.BodyText, DP.Ink2);
        sub.Margin = new Thickness(0, 4, 0, DP.Space.L);
        sp.Children.Add(sub);
        sp.Children.Add(SamplePage.PanelMock(null));
        var tc = SamplePage.TypeCard();
        tc.Margin = new Thickness(0, DP.Space.XL, 0, 0);
        sp.Children.Add(tc);
        return sp;
    }

    static System.Windows.Media.Imaging.BitmapSource Stack(List<System.Windows.Media.Imaging.BitmapSource> rows)
    {
        int w = rows.Max(r => r.PixelWidth), h = rows.Sum(r => r.PixelHeight);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            double y = 0;
            foreach (var r in rows) { dc.DrawImage(r, new Rect(0, y, r.PixelWidth, r.PixelHeight)); y += r.PixelHeight; }
        }
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(dv);
        return bmp;
    }
}
