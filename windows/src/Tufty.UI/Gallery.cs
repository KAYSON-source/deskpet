using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Tufty.Core;

namespace Tufty.UI;

/// 出图检查：每种语言 × 每种风格 × 浅色 / 深色，把一页界面画成图片（不开窗口）。
/// 每个组合一张大图（2 倍），再把同一种语言、同一种风格的浅色和深色并排拼一张（1 倍）方便看
public static class Gallery
{
    /// page = 怎么搭这一页（每个组合重建一次）；width = 页面宽度。返回写出的文件
    public static List<string> RenderAll(string outDir, string name, Func<FrameworkElementFactoryArgs, System.Windows.FrameworkElement> page, double width,
                                         IEnumerable<string>? languages = null, IEnumerable<string>? themes = null)
    {
        var files = new List<string>();
        Exception? error = null;
        var t = new Thread(() =>
        {
            try
            {
                string before = Text.Language;
                var (theme0, dark0) = (DP.Theme, DP.Dark);
                try
                {
                    foreach (var lang in languages ?? Text.All)
                    {
                        Text.Use(lang);
                        foreach (var th in themes?.Select(id => DPTheme.All.First(x => x.Id == id)) ?? DPTheme.All)
                        {
                            DP.Theme = th;
                            var pair = new List<BitmapSource>();
                            foreach (bool dark in new[] { false, true })
                            {
                                DP.Dark = dark;
                                var big = Snapshot.Render(page(new(lang, th, dark)), width, 2);
                                string f = Path.Combine(outDir, $"{name}-{lang}-{th.Id}-{(dark ? "dark" : "light")}.png");
                                Snapshot.Save(big, f);
                                files.Add(f);
                                pair.Add(Snapshot.Render(page(new(lang, th, dark)), width, 1));
                            }
                            string both = Path.Combine(outDir, "pairs", $"{name}-{lang}-{th.Id}.png");
                            Snapshot.Save(Snapshot.SideBySide(pair, 16, Color.FromRgb(0x80, 0x80, 0x80)), both);
                            files.Add(both);
                        }
                    }
                }
                finally
                {
                    Text.Use(before);
                    (DP.Theme, DP.Dark) = (theme0, dark0);
                }
            }
            catch (Exception e) { error = e; }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (error != null) throw new InvalidOperationException("出图失败", error);
        return files;
    }

    /// 样板页
    public static List<string> Sample(string outDir, string? avatarPng = null) =>
        RenderAll(outDir, "sample", _ => SamplePage.Build(avatarPng is { } p && File.Exists(p) ? Load(p) : null), SamplePage.Width);

    /// 托盘面板：6 种情况并排（3 × 2）
    public static List<string> Panel(string outDir, string? avatarPng = null) =>
        RenderAll(outDir, "panel", _ => PanelSheet.Build(avatarPng is { } p && File.Exists(p) ? Load(p) : null), PanelSheet.Width);

    /// 托盘面板（V07 / V08 评审）：改版前 / 新版纯色 / 新版轻玻璃 / 300 宽对照 + 新版各种情况。dango = 默认团子的头像
    public static List<string> StickerPanel(string outDir, string? avatarPng, ImageSource? dango, string[]? languages = null, string[]? themes = null)
    {
        ImageSource? Head() => avatarPng is { } p && File.Exists(p) ? Load(p) : null;
        var all = new List<string>();
        all.AddRange(RenderAll(outDir, "panel-compare", _ => StickerPanelSheet.Compare(Head(), dango), StickerPanelSheet.CompareWidth, languages, themes));
        all.AddRange(RenderAll(outDir, "panel-all", _ => StickerPanelSheet.All(Head(), dango), StickerPanelSheet.AllWidth, languages, themes));
        return all;
    }

    /// 「我的桌宠」：每种情况一组
    public static List<string> Pets(string outDir, string? avatarPng = null, string[]? cases = null, string[]? languages = null, string[]? themes = null,
                                    Func<PetInfo, PetStyle, ImageSource?>? portrait = null)
    {
        var head = avatarPng is { } p && File.Exists(p) ? avatarPng : null;
        var all = new List<string>();
        foreach (var c in cases ?? PetsSheet.Cases)
            all.AddRange(RenderAll(outDir, $"pets-{c}", _ => PetsSheet.Build(c, head != null ? Load(head) : null, portrait), PetsSheet.Width, languages, themes));
        return all;
    }

    /// 聊天输入框：几种情况一张
    public static List<string> Chat(string outDir, string? avatarPng, ImageSource? dango, string[]? languages = null, string[]? themes = null) =>
        RenderAll(outDir, "chat", _ => ChatSheet.Build(avatarPng is { } p && File.Exists(p) ? Load(p) : null, dango), ChatSheet.Width, languages, themes);

    /// 新手介绍：每页一组
    public static List<string> Onboarding(string outDir, System.Windows.Media.ImageSource? mascot, string[]? cases = null, string[]? languages = null, string[]? themes = null)
    {
        var all = new List<string>();
        foreach (var c in cases ?? [.. OnboardingSheet.Cases, "about"])
            all.AddRange(c == "about"
                ? RenderAll(outDir, "about", _ => AboutPage.Build("1.0.0"), AboutPage.Width, languages, themes)
                : RenderAll(outDir, $"onboarding-{c}", _ => OnboardingSheet.Build(c, mascot), OnboardingPage.WindowSize.Width, languages, themes));
        return all;
    }

    /// 设置页：每种情况一组
    public static List<string> Settings(string outDir, string[]? cases = null, string[]? languages = null, string[]? themes = null)
    {
        var all = new List<string>();
        foreach (var c in cases ?? SettingsSheet.Cases)
            all.AddRange(RenderAll(outDir, $"settings-{c}", _ => SettingsSheet.Build(c), SettingsSheet.Width, languages, themes));
        return all;
    }

    internal static BitmapImage Load(string path)
    {
        var b = new BitmapImage();
        b.BeginInit();
        b.CacheOption = BitmapCacheOption.OnLoad;
        b.UriSource = new Uri(Path.GetFullPath(path));
        b.EndInit();
        b.Freeze();
        return b;
    }
}

/// 出图时这一页是哪个组合
public readonly record struct FrameworkElementFactoryArgs(string Language, DPTheme Theme, bool Dark);
