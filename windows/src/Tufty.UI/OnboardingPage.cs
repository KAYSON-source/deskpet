using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Tufty.Core;

namespace Tufty.UI;

/// 首次启动的介绍（和 Mac 版 DPOnboardingModel 一样）：3 页，最后一页直接选第一张照片。
/// 界面只管翻页；选好照片、跳过都交给 App（OnPhoto / OnSkip），由 App 关窗口、打开新建向导
public sealed class OnboardingModel
{
    public const int PageCount = 3;

    public int Page { get; private set; }
    /// 默认团子的全身照（第一页的插图）
    public ImageSource? Mascot { get; }
    /// 隐藏全部桌宠的快捷键键帽（没注册就是 null，不提）
    public IReadOnlyList<string>? HideKeys { get; }
    public Action<string> OnPhoto = _ => { };
    public Action OnSkip = () => { };
    /// 打开选照片的对话框（窗口来设）
    public Action PickPhoto = () => { };
    public event Action? Changed;

    public OnboardingModel(ImageSource? mascot = null, IReadOnlyList<string>? hideKeys = null)
    {
        Mascot = mascot;
        HideKeys = hideKeys;
    }

    public bool IsFirst => Page == 0;
    public bool IsLast => Page == PageCount - 1;

    public void Next() => Go(Page + 1);
    public void Back() => Go(Page - 1);
    public void Go(int p)
    {
        p = Math.Clamp(p, 0, PageCount - 1);
        if (p == Page) return;
        Page = p;
        Changed?.Invoke();
    }

    /// 选好了一张照片（选的、拖进来的都走这里）
    public void Choose(string path) => OnPhoto(path);
    public void Skip() => OnSkip();
}

/// 介绍的页面：上面是这一页，下面一条底栏（跳过 · 页点 · 上一步 / 下一步）
public sealed class OnboardingPage
{
    public static readonly Size WindowSize = new(760, 560);
    /// 出图时关掉动画（不然团子还没弹出来）
    public static bool Animated = true;

    readonly OnboardingModel m;
    readonly Grid root = new();
    readonly Border content = new() { ClipToBounds = true };
    int shown = -1;

    public OnboardingPage(OnboardingModel model)
    {
        m = model;
        root.RowDefinitions.Add(new RowDefinition());
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Children.Add(content);
        m.Changed += () => Rebuild(animate: true);
        Rebuild(animate: false);
    }

    public FrameworkElement View => root;

    /// 换风格、翻页都整页重搭
    public void Rebuild() => Rebuild(animate: false);

    void Rebuild(bool animate)
    {
        root.Background = DP.B(DP.Canvas);
        var page = m.Page switch { 0 => Welcome(), 1 => Play(), _ => FirstPet() };
        bool forward = m.Page >= shown;
        shown = m.Page;
        content.Child = page;
        if (animate)
        {
            // 新的一页从旁边淡进来（往后翻从右边，往前翻从左边）
            var tt = new TranslateTransform(forward ? 24 : -24, 0);
            page.RenderTransform = tt;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, TimeSpan.FromSeconds(0.32)) { EasingFunction = ease });
            page.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.25)));
        }
        var old = root.Children.OfType<Border>().FirstOrDefault(b => b.Tag as string == "footer");
        if (old != null) root.Children.Remove(old);
        var f = Footer();
        Grid.SetRow(f, 1);
        root.Children.Add(f);
    }

    /// 窗口转进来的按键：← → 翻页，回车 = 下一步 / 选照片，Esc = 跳过。返回 true = 用掉了
    public bool HandleKey(Key key)
    {
        switch (key)
        {
            case Key.Right when !m.IsLast: m.Next(); return true;
            case Key.Left when !m.IsFirst: m.Back(); return true;
            case Key.Enter: if (m.IsLast) m.PickPhoto(); else m.Next(); return true;
            case Key.Escape: m.Skip(); return true;
        }
        return false;
    }

    // MARK: 底栏

    Border Footer()
    {
        var dock = new DockPanel { LastChildFill = false };
        var left = m.IsLast
            ? UI.Button(Text.One("onboarding.footer.playFirst"), ButtonKind.Ghost, ButtonSize.Regular, m.Skip)
            : UI.Button(Text.One("onboarding.footer.skip"), ButtonKind.Ghost, ButtonSize.Regular, m.Skip);
        if (m.IsLast) left.ToolTip = Text.One("onboarding.footer.playFirst.help");
        DockPanel.SetDock(left, Dock.Left);
        dock.Children.Add(left);

        var right = new StackPanel { Orientation = Orientation.Horizontal };
        if (!m.IsFirst)
        {
            var back = UI.Button(Text.One("onboarding.footer.back"), ButtonKind.Secondary, ButtonSize.Regular, m.Back);
            back.Margin = new Thickness(0, 0, DP.Space.S, 0);
            right.Children.Add(back);
        }
        right.Children.Add(m.IsLast
            ? UI.Button(Text.One("onboarding.footer.choosePhoto"), ButtonKind.Primary, ButtonSize.Regular, () => m.PickPhoto())
            : UI.Button(Text.One("onboarding.footer.next"), ButtonKind.Primary, ButtonSize.Regular, m.Next));
        DockPanel.SetDock(right, Dock.Right);
        dock.Children.Add(right);

        // 页点放在正中间（不跟着两边按钮的宽度跑）
        var dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < OnboardingModel.PageCount; i++)
        {
            int k = i;
            bool on = i == m.Page;
            var b = new Button
            {
                Content = new Border { Width = on ? 18 : 7, Height = 7, CornerRadius = new CornerRadius(3.5), Background = DP.B(on ? DP.Accent : DP.Ink3.Opacity(0.35)) },
                Template = Plain(), Cursor = Cursors.Hand, Margin = new Thickness(3.5, 0, 3.5, 0), Padding = new Thickness(0), Focusable = false,
            };
            b.Click += (_, _) => m.Go(k);
            AutomationProperties.SetName(b, Text.One("onboarding.footer.page.a11y", ("页数", $"{i + 1}")));
            if (on) AutomationProperties.SetItemStatus(b, Text.One("win.ui.selected"));
            dots.Children.Add(b);
        }
        var g = new Grid();
        g.Children.Add(dock);
        g.Children.Add(dots);
        return new Border
        {
            Tag = "footer", Child = g, Padding = new Thickness(28, DP.Space.M + 2, 28, DP.Space.M + 2),
            Background = DP.B(DP.Surface), BorderBrush = DP.B(DP.Hairline), BorderThickness = new Thickness(0, 0.5, 0, 0),
        };
    }

    /// 每页的标题 + 一段话（居中）
    static FrameworkElement Heading(string title, string text)
    {
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var t = UI.Label(title, DP.Display, DP.Ink);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        sp.Children.Add(t);
        var d = UI.Label(text, Fonts.Body(14), DP.Ink2, wrap: true, maxLines: 4);
        d.TextAlignment = TextAlignment.Center;
        d.HorizontalAlignment = HorizontalAlignment.Center;
        d.MaxWidth = 540;
        d.LineHeight = 22;
        d.Margin = new Thickness(0, DP.Space.S, 0, 0);
        sp.Children.Add(d);
        return sp;
    }

    // MARK: 1 欢迎

    FrameworkElement Welcome()
    {
        var art = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Height = 236 };
        var card = PhotoCard();
        card.RenderTransform = new RotateTransform(-6);
        card.RenderTransformOrigin = new Point(0.5, 0.5);
        card.VerticalAlignment = VerticalAlignment.Center;
        art.Children.Add(card);
        var arrows = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(DP.Space.XL, 0, DP.Space.XL, 0) };
        var sp = UI.Icon("sparkles", 18, DP.Amber);
        sp.HorizontalAlignment = HorizontalAlignment.Center;
        arrows.Children.Add(sp);
        var ar = UI.Icon("arrow.right", 22, DP.AccentText);
        ar.HorizontalAlignment = HorizontalAlignment.Center;
        ar.Margin = new Thickness(0, 4, 0, 0);
        arrows.Children.Add(ar);
        art.Children.Add(arrows);
        var mascot = Mascot();
        art.Children.Add(mascot);
        AutomationProperties.SetName(art, Text.One("onboarding.welcome.art.a11y"));

        // 团子从下面弹出来、渐显（和 Mac 一样，打开后一会儿）
        if (!Animated) goto done;
        var st = new ScaleTransform(0.85, 0.85);
        mascot.RenderTransform = st;
        mascot.RenderTransformOrigin = new Point(0.5, 1);
        mascot.Opacity = 0;
        var spring = new ElasticEase { Oscillations = 1, Springiness = 6, EasingMode = EasingMode.EaseOut };
        var begin = TimeSpan.FromSeconds(0.15);
        st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, TimeSpan.FromSeconds(0.6)) { BeginTime = begin, EasingFunction = spring });
        st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, TimeSpan.FromSeconds(0.6)) { BeginTime = begin, EasingFunction = spring });
        mascot.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromSeconds(0.3)) { BeginTime = begin });
        done:

        var page = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(40, 28, 40, DP.Space.L) };
        page.Children.Add(art);
        var h = Heading(Text.One("onboarding.welcome.title"), Text.One("onboarding.welcome.text"));
        h.Margin = new Thickness(0, DP.Space.XL, 0, 0);
        page.Children.Add(h);
        return page;
    }

    /// 一张「照片」：拍立得白边 + 天空色 + 人的剪影（照片本身的颜色，不跟风格走）
    static FrameworkElement PhotoCard()
    {
        var sky = new Grid { Width = 124, Height = 132, ClipToBounds = true };
        sky.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(3),
            Background = new LinearGradientBrush(Color.FromRgb(158, 199, 237), Color.FromRgb(237, 219, 189), 90),
        });
        // 人：圆头 + 肩膀（压在照片下边）
        var person = new Canvas { Width = 124, Height = 132 };
        var ink = new SolidColorBrush(Color.FromArgb(217, 92, 79, 74));
        var head = new Ellipse { Width = 44, Height = 48, Fill = ink };
        Canvas.SetLeft(head, 40); Canvas.SetTop(head, 38);
        person.Children.Add(head);
        var body = new Path
        {
            Fill = ink,
            Data = Geometry.Parse("M 14,140 C 14,104 34,90 62,90 C 90,90 110,104 110,140 Z"),
        };
        person.Children.Add(body);
        sky.Children.Add(person);
        var sp = new StackPanel();
        sp.Children.Add(new Border { Child = sky, CornerRadius = new CornerRadius(3), ClipToBounds = true });
        var label = new TextBlock
        {
            Text = Text.One("onboarding.welcome.art.photo"), FontFamily = Fonts.Family(FontDesign.Default), FontSize = 11, FontWeight = FontWeights.Medium,
            Foreground = new SolidColorBrush(Color.FromRgb(89, 89, 89)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        sp.Children.Add(new Border { Height = 30, Child = label });
        return new Border
        {
            Child = sp, Padding = new Thickness(9, 9, 9, 0), CornerRadius = new CornerRadius(6),
            Background = new SolidColorBrush(DP.Dark ? Color.FromRgb(240, 240, 240) : Colors.White),
            Effect = new DropShadowEffect { Color = Colors.Black, Opacity = 0.16, BlurRadius = 20, ShadowDepth = 5, Direction = 270 },
        };
    }

    /// 团子站在地上，头上一个气泡
    FrameworkElement Mascot()
    {
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
        var hi = new Border
        {
            Child = new TextBlock { Text = Text.One("onboarding.welcome.art.hi"), FontFamily = Fonts.Family(FontDesign.Default), FontSize = 13, FontWeight = FontWeights.Medium, Foreground = new SolidColorBrush(Color.FromRgb(38, 38, 38)) },
            Padding = new Thickness(12, 6, 12, 6), CornerRadius = new CornerRadius(14), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center,
            Effect = new DropShadowEffect { Color = Colors.Black, Opacity = 0.12, BlurRadius = 6, ShadowDepth = 1, Direction = 270 },
            Margin = new Thickness(0, 0, 0, 2),
        };
        sp.Children.Add(hi);
        var g = new Grid { Height = 176 };
        g.Children.Add(new Ellipse
        {
            Width = 90, Height = 14, Fill = new SolidColorBrush(Color.FromArgb(36, 0, 0, 0)), VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, -1), Effect = new BlurEffect { Radius = 6 },
        });
        if (m.Mascot is { } img)
        {
            var i = new Image { Source = img, Height = 170, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 4) };
            RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
            g.Children.Add(i);
        }
        else
        {
            var ic = UI.Icon("pawprint.fill", 80, DP.AccentText);
            ic.HorizontalAlignment = HorizontalAlignment.Center; ic.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(ic);
        }
        sp.Children.Add(g);
        return sp;
    }

    // MARK: 2 和它玩

    FrameworkElement Play()
    {
        var page = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(40, 30, 40, DP.Space.M) };
        page.Children.Add(Heading(Text.One("onboarding.play.title"), Text.One("onboarding.play.text")));
        var grid = new UniformGrid { Columns = 3, MaxWidth = 632, Margin = new Thickness(0, DP.Space.L + 2, 0, 0) };
        (string, string, string, DPColor)[] items =
        [
            ("hand.point.up.left.fill", "onboarding.play.pat", "onboarding.play.pat.detail", DP.Rose),
            ("fork.knife", "onboarding.play.feed", "onboarding.play.feed.detail", DP.Amber),
            ("hand.draw.fill", "onboarding.play.fling", "onboarding.play.fling.detail", DP.AccentText),
            ("moon.zzz.fill", "onboarding.play.rhythm", "onboarding.play.rhythm.detail", DP.Sage),
            ("doc.fill", "onboarding.play.eatFiles", "onboarding.play.eatFiles.detail", DP.Ink2),
            ("arrow.right.to.line", "onboarding.play.quiet", "onboarding.play.quiet.detail", DP.AccentText),
        ];
        foreach (var (sym, t, d, tint) in items) grid.Children.Add(Feature(sym, Text.One(t), Text.One(d), tint));
        page.Children.Add(grid);
        var hint = TrayHint();
        hint.Margin = new Thickness(0, DP.Space.L + 2, 0, 0);
        page.Children.Add(hint);
        return page;
    }

    static FrameworkElement Feature(string symbol, string title, string detail, DPColor tint)
    {
        var dock = new DockPanel();
        var ic = new Border
        {
            Width = 34, Height = 34, CornerRadius = new CornerRadius(DP.Radius.S + 1), Background = DP.B(tint.Opacity(0.14)),
            Child = Center(UI.Icon(symbol, 14, tint)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, DP.Space.S + 2, 0),
        };
        DockPanel.SetDock(ic, Dock.Left);
        dock.Children.Add(ic);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var tl = UI.Label(title, DP.Headline, DP.Ink);
        tl.TextTrimming = TextTrimming.CharacterEllipsis;
        text.Children.Add(tl);
        var dl = UI.Label(detail, DP.Caption, DP.Ink3, wrap: true, maxLines: 2);
        dl.Margin = new Thickness(0, 2, 0, 0);
        text.Children.Add(dl);
        dock.Children.Add(text);
        return new Border
        {
            Child = dock, Padding = new Thickness(DP.Space.M), MinHeight = 70, Margin = new Thickness(DP.Space.M / 2),
            CornerRadius = new CornerRadius(DP.Radius.M), Background = DP.B(DP.Surface), BorderBrush = DP.B(DP.Hairline), BorderThickness = new Thickness(0.5),
        };
    }

    static T Center<T>(T e) where T : FrameworkElement
    {
        e.HorizontalAlignment = HorizontalAlignment.Center;
        e.VerticalAlignment = VerticalAlignment.Center;
        return e;
    }

    /// 一小段「任务栏」：告诉你它住在哪（右下角托盘，爪印亮着），看不到的话去 ^ 里找
    FrameworkElement TrayHint()
    {
        bool dark = DP.Dark;
        uint fgHex = dark ? 0xF0F0F0u : 0x333333u;
        var fg = new SolidColorBrush(dark ? Color.FromRgb(240, 240, 240) : Color.FromRgb(51, 51, 51));
        var bar = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        FrameworkElement Glyph(string name, double size) { var t = UI.Icon(name, size, new DPColor(fgHex, fgHex)); t.VerticalAlignment = VerticalAlignment.Center; return t; }
        bar.Children.Add(Glyph("chevron.up", 10));
        var paw = new Border
        {
            Child = Glyph("pawprint.fill", 12), Padding = new Thickness(6, 3, 6, 3), Margin = new Thickness(9, 0, 9, 0), CornerRadius = new CornerRadius(4),
            Background = DP.B(DP.Accent.Opacity(0.18)), BorderBrush = DP.B(DP.Accent), BorderThickness = new Thickness(1.2),
        };
        bar.Children.Add(paw);
        var wifi = Glyph("wifi", 12); wifi.Margin = new Thickness(0, 0, 8, 0); bar.Children.Add(wifi);
        var vol = Glyph("speaker.wave.2.fill", 12); vol.Margin = new Thickness(0, 0, 8, 0); bar.Children.Add(vol);
        bar.Children.Add(Glyph("battery.75percent.fill", 13));
        var clock = new TextBlock
        {
            Text = "12:30", FontFamily = Fonts.Family(FontDesign.Default), FontSize = 11, FontWeight = FontWeights.Medium, Foreground = fg,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0),
        };
        bar.Children.Add(clock);
        var mini = new Border
        {
            Child = bar, Height = 28, Padding = new Thickness(10, 0, 10, 0), CornerRadius = new CornerRadius(6), VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(dark ? Color.FromRgb(32, 32, 32) : Color.FromRgb(238, 238, 238)),
            BorderBrush = new SolidColorBrush(dark ? Color.FromArgb(31, 255, 255, 255) : Color.FromArgb(20, 0, 0, 0)), BorderThickness = new Thickness(0.5),
        };
        AutomationProperties.SetName(mini, Text.One("onboarding.menuBar.art.a11y"));

        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(DP.Space.M, 0, 0, 0) };
        words.Children.Add(UI.Label(Text.One("onboarding.menuBar.title"), Fonts.Body(13, FontWeights.SemiBold), DP.Ink));
        var line = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
        void Word(string s) { var l = UI.Label(s, DP.Callout, DP.Ink3); l.VerticalAlignment = VerticalAlignment.Center; l.Margin = new Thickness(0, 0, 4, 0); line.Children.Add(l); }
        Word(Text.One("onboarding.menuBar.click"));
        if (m.HideKeys is { Count: > 0 } keys)
        {
            Word("·");
            var caps = UI.KeyCaps(keys);
            caps.VerticalAlignment = VerticalAlignment.Center;
            caps.Margin = new Thickness(0, 0, 4, 0);
            line.Children.Add(caps);
            Word(Text.One("onboarding.menuBar.hideKeys"));
        }
        words.Children.Add(line);
        var more = UI.Label(Text.One("win.onboarding.tray.overflow"), DP.Caption, DP.Ink3);
        more.Margin = new Thickness(0, 2, 0, 0);
        words.Children.Add(more);

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(mini);
        row.Children.Add(words);
        return new Border
        {
            Child = row, HorizontalAlignment = HorizontalAlignment.Center, Padding = new Thickness(DP.Space.L, DP.Space.S + 2, DP.Space.L + 6, DP.Space.S + 2),
            CornerRadius = new CornerRadius(30), Background = DP.B(DP.Surface.Opacity(0.6)),
        };
    }

    // MARK: 3 做第一只

    Rectangle? dash;

    FrameworkElement FirstPet()
    {
        var page = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(40, 30, 40, DP.Space.L) };
        page.Children.Add(Heading(Text.One("onboarding.first.title"), Text.One("onboarding.first.text")));
        var row = new Grid { MaxWidth = 640, Margin = new Thickness(0, DP.Space.L + 2, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(232) });
        var zone = DropZone();
        row.Children.Add(zone);
        var tips = Tips();
        tips.Margin = new Thickness(DP.Space.L, 0, 0, 0);
        Grid.SetColumn(tips, 1);
        row.Children.Add(tips);
        page.Children.Add(row);
        return page;
    }

    FrameworkElement DropZone()
    {
        var g = new Grid { Height = 210, Cursor = Cursors.Hand, Background = Brushes.Transparent, AllowDrop = true };
        dash = new Rectangle
        {
            RadiusX = DP.Radius.L, RadiusY = DP.Radius.L, StrokeThickness = 1.2, StrokeDashArray = [7 / 1.2, 5 / 1.2],
            Stroke = DP.B(DP.Ink3.Opacity(0.5)), Fill = DP.B(DP.Surface),
        };
        g.Children.Add(dash);
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(DP.Space.L) };
        sp.Children.Add(Center(UI.Icon("photo.on.rectangle.angled", 40, DP.AccentText)));
        var t = UI.Label(Text.One("onboarding.first.drop.title"), DP.Headline, DP.Ink);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        t.Margin = new Thickness(0, DP.Space.S + 2, 0, 0);
        sp.Children.Add(t);
        var d = UI.Label(Text.One("onboarding.first.drop.detail"), DP.Callout, DP.Ink3);
        d.HorizontalAlignment = HorizontalAlignment.Center;
        d.Margin = new Thickness(0, DP.Space.S + 2, 0, 0);
        sp.Children.Add(d);
        g.Children.Add(sp);
        g.MouseLeftButtonUp += (_, _) => m.PickPhoto();
        g.DragEnter += (_, e) => { if (PhotoDrop.Accepts(e.Data)) Highlight(true); };
        g.DragOver += (_, e) => { e.Effects = PhotoDrop.Accepts(e.Data) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        g.DragLeave += (_, _) => Highlight(false);
        g.Drop += (_, e) =>
        {
            Highlight(false);
            if (PhotoDrop.Receive(e.Data) is { } path) m.Choose(path);
        };
        AutomationProperties.SetName(g, Text.One("onboarding.first.drop.a11y"));
        return g;
    }

    void Highlight(bool on)
    {
        if (dash == null) return;
        dash.Stroke = DP.B(on ? DP.Accent : DP.Ink3.Opacity(0.5));
        dash.StrokeThickness = on ? 2 : 1.2;
        dash.Fill = DP.B(on ? DP.AccentSoft : DP.Surface);
    }

    static FrameworkElement Tips()
    {
        var sp = new StackPanel();
        sp.Children.Add(UI.Label(Text.One("onboarding.first.tips.title"), DP.Headline, DP.Ink));
        void Tip(string symbol, string key)
        {
            var dock = new DockPanel { Margin = new Thickness(0, DP.Space.M, 0, 0) };
            var ic = UI.Icon(symbol, 12, DP.AccentText);
            ic.Width = 18; ic.Margin = new Thickness(0, 3, 8, 0); ic.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(ic, Dock.Left);
            dock.Children.Add(ic);
            dock.Children.Add(UI.Label(Text.One(key), DP.Callout, DP.Ink2, wrap: true, maxLines: 3));
            sp.Children.Add(dock);
        }
        Tip("face.smiling", "onboarding.first.tips.clear");
        Tip("figure.stand", "onboarding.first.tips.body");
        Tip("person.2", "onboarding.first.tips.group");
        var div = UI.Divider();
        div.Margin = new Thickness(0, DP.Space.M, 0, 0);
        sp.Children.Add(div);
        Tip("lock.fill", "onboarding.first.tips.local");
        return new Border { Child = sp, Padding = new Thickness(DP.Space.L), Height = 210, CornerRadius = new CornerRadius(DP.Radius.L), Background = DP.B(DP.Surface) };
    }

    static ControlTemplate Plain()
    {
        var t = new ControlTemplate(typeof(Button));
        t.VisualTree = new FrameworkElementFactory(typeof(ContentPresenter));
        return t;
    }
}
