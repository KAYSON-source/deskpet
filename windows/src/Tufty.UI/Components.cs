using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Tufty.Core;

namespace Tufty.UI;

/// 按钮的种类：一个页面里通常只有一个 Primary
public enum ButtonKind
{
    /// 主要操作（强调色实心）
    Primary,
    /// 次要操作（浅色实心 + 细描边）
    Secondary,
    /// 文字按钮（没有底色，鼠标移上去才出现淡淡的底）
    Ghost,
    /// 删除等危险操作（砖红色字）
    Destructive,
}

public enum ButtonSize { Small, Regular, Large }

/// 桌宠现在在哪 / 在干嘛（和 Mac 版 DPPetStatus 一样）
public enum PetStatus { OnDesk, Sleeping, Docked, Hidden, Stored, Following }

public enum ChipTone { Neutral, Accent, Good, Warn, Bad }

/// 一种属性（饱食、亲密……）：图标、名字、颜色、低于多少算「不好」
public sealed record Stat(string Name, string Symbol, DPColor Tint, double? Low = null, string? LowText = null)
{
    public static Stat Hunger => new(Text.One("ui.stat.hunger.name"), "fork.knife", DP.Amber, 25, Text.One("ui.stat.hunger.low"));
    public static Stat Affection => new(Text.One("ui.stat.affection.name"), "heart.fill", DP.Rose);
    public static Stat Mood => new(Text.One("ui.stat.mood.name"), "face.smiling", DP.Sage, 25, Text.One("ui.stat.mood.low"));
}

/// 和 Mac 版 Components 一样的一套组件。都是调用一次搭一块界面（风格一换整页重建）
public static class UI
{
    static UI() => ButtonFeedback.Register();
    // MARK: 文字

    public static TextBlock Label(string text, TextStyle style, DPColor color, bool wrap = false, int maxLines = 1)
    {
        var t = new TextBlock
        {
            Text = text,
            FontFamily = style.Family,
            FontSize = style.Size,
            FontWeight = style.Weight,
            Foreground = DP.B(color),
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
            TextTrimming = wrap && maxLines > 1 ? TextTrimming.None : TextTrimming.CharacterEllipsis,
        };
        if (style.Tabular) Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular);
        TextOptions.SetTextFormattingMode(t, TextFormattingMode.Ideal);
        return t;
    }

    // MARK: 图标（Mac 的 SF Symbols → Windows 自带的 Segoe Fluent Icons；Windows 10 上是 Segoe MDL2 Assets，大部分编号一样）

    static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public static FrameworkElement Icon(string symbol, double size, DPColor color)
    {
        if (Icons.Drawn(symbol) is var (data, stroke))
        {
            var g = Geometry.Parse(data).Clone();
            g.Transform = new ScaleTransform(size / 16, size / 16);
            g.Freeze();
            return new System.Windows.Shapes.Path
            {
                Data = g,
                Stroke = DP.B(color),
                StrokeThickness = stroke * size / 16,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = size, Height = size,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Focusable = false,
            };
        }
        var t = new TextBlock
        {
            Text = Icons.Glyph(symbol),
            FontFamily = IconFont,
            FontSize = size,
            Foreground = DP.B(color),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        t.Focusable = false;   // 图标只是装饰
        return t;
    }

    // MARK: 按钮

    /// 一个真的 WPF 按钮（键盘 Tab / 回车 / 空格、读屏都能用），外观自己画：normal / hover / pressed 三种底
    static Button StyledButton(FrameworkElement content, Func<bool, bool, Brush> background, Brush? border, CornerRadius radius,
                               Thickness padding, double minHeight, Effect? shadow = null)
    {
        var b = new Button { Content = content, Focusable = true, Cursor = Cursors.Hand, MinHeight = minHeight, Padding = padding,
                             HorizontalContentAlignment = HorizontalAlignment.Center };
        var tpl = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border), "bd");
        bd.SetValue(Border.CornerRadiusProperty, radius);
        bd.SetValue(Border.BackgroundProperty, background(false, false));
        if (border != null) { bd.SetValue(Border.BorderBrushProperty, border); bd.SetValue(Border.BorderThicknessProperty, new Thickness(0.5)); }
        bd.SetValue(Border.PaddingProperty, padding);
        if (shadow != null) bd.SetValue(UIElement.EffectProperty, shadow);
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
        cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        tpl.VisualTree = bd;
        var hover = ButtonFeedback.WhenEnabled(UIElement.IsMouseOverProperty);
        hover.Setters.Add(new Setter(Border.BackgroundProperty, background(true, false), "bd"));
        var press = ButtonFeedback.WhenEnabled(ButtonBase.IsPressedProperty);
        press.Setters.Add(new Setter(Border.BackgroundProperty, background(true, true), "bd"));


        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45, "bd"));
        tpl.Triggers.Add(hover); tpl.Triggers.Add(press); tpl.Triggers.Add(disabled);
        // 键盘焦点：一圈强调色细框（不用系统那种虚线）
        b.FocusVisualStyle = FocusRing(radius);
        b.Template = tpl;
        return b;
    }

    /// 能选中的一格（造型格子、装扮小按钮；和 Mac OutfitTile / DressChip 一样）：
    /// 选中的有强调色描边（selectedLine 粗），悬停时边深一点，按下时缩一点
    public static Button SelectTile(FrameworkElement content, bool selected, double radius, Thickness padding, string name,
                                    double selectedLine, bool tintSelected = false)
    {
        var b = new Button { Content = content, Focusable = true, Cursor = Cursors.Hand, Padding = padding,
                             HorizontalContentAlignment = HorizontalAlignment.Stretch };
        var tpl = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border), "bd");
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        bd.SetValue(Border.BackgroundProperty, selected && tintSelected ? DP.B(DP.Accent.Opacity(0.14)) : DP.B(DP.Surface));
        bd.SetValue(Border.BorderBrushProperty, selected ? DP.B(DP.Accent) : DP.B(DP.Hairline));
        bd.SetValue(Border.BorderThicknessProperty, new Thickness(selected ? selectedLine : 0.5));
        bd.SetValue(Border.PaddingProperty, padding);
        bd.SetValue(UIElement.RenderTransformOriginProperty, new Point(0.5, 0.5));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
        cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        tpl.VisualTree = bd;
        if (!selected)
        {
            var hover = ButtonFeedback.WhenEnabled(UIElement.IsMouseOverProperty);
            hover.Setters.Add(new Setter(Border.BorderBrushProperty, DP.B(DP.Ink3.Opacity(0.6)), "bd"));
            hover.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1), "bd"));
            tpl.Triggers.Add(hover);
        }
        var press = ButtonFeedback.WhenEnabled(ButtonBase.IsPressedProperty);

        press.Setters.Add(new Setter(UIElement.OpacityProperty, 0.85, "bd"));
        tpl.Triggers.Add(press);
        b.FocusVisualStyle = FocusRing(new CornerRadius(radius));
        b.Template = tpl;
        AutomationProperties.SetName(b, name);
        if (selected) AutomationProperties.SetItemStatus(b, Text.One("win.ui.selected"));
        return b;
    }

    internal static Style FocusRing(CornerRadius radius) => FocusRing(radius, SystemParameters.HighContrast);

    internal static Style FocusRing(CornerRadius radius, bool highContrast)
    {
        var s = new Style();
        var tpl = new ControlTemplate();
        var r = new FrameworkElementFactory(typeof(Border));
        if (highContrast) r.SetResourceReference(Border.BorderBrushProperty, SystemColors.HighlightBrushKey);
        else r.SetValue(Border.BorderBrushProperty, DP.B(DP.AccentText));
        r.SetValue(Border.BorderThicknessProperty, new Thickness(2));
        r.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius.TopLeft + 2));
        r.SetValue(FrameworkElement.MarginProperty, new Thickness(-3));
        tpl.VisualTree = r;
        s.Setters.Add(new Setter(Control.TemplateProperty, tpl));
        return s;
    }

    static SolidColorBrush Mix(DPColor baseColor, DPColor overlay, double a)
    {
        var b = DP.C(baseColor); var o = DP.C(overlay);
        byte M(byte x, byte y) => (byte)Math.Round(x + (y - x) * a);
        var c = Color.FromArgb(b.A, M(b.R, o.R), M(b.G, o.G), M(b.B, o.B));
        var br = new SolidColorBrush(c); br.Freeze(); return br;
    }

    public static Button Button(string title, ButtonKind kind = ButtonKind.Secondary, ButtonSize size = ButtonSize.Regular,
                                Action? click = null, string? symbol = null, bool symbolAfter = false)
    {
        var fg = kind switch
        {
            ButtonKind.Primary => DP.OnAccent,
            ButtonKind.Secondary => DP.Ink,
            ButtonKind.Ghost => DP.AccentText,
            _ => DP.Brick,
        };
        var label = Label(title, Fonts.Body(size == ButtonSize.Small ? 12 : 13, FontWeights.SemiBold), fg);
        FrameworkElement content = label;
        if (symbol != null)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = Icon(symbol, size == ButtonSize.Small ? 11 : 12, fg);
            // 图标一般在字前面；「详情 ›」这种在后面
            if (symbolAfter) { ic.Margin = new Thickness(4, 1, 0, 0); ic.VerticalAlignment = VerticalAlignment.Center; sp.Children.Add(label); sp.Children.Add(ic); }
            else { ic.Margin = new Thickness(0, 0, 6, 0); sp.Children.Add(ic); sp.Children.Add(label); }
            content = sp;
        }
        double h = size == ButtonSize.Small ? 24 : size == ButtonSize.Large ? 36 : 30;
        double px = size == ButtonSize.Small ? 10 : size == ButtonSize.Large ? 20 : 14;
        var radius = new CornerRadius(h / 2);      // 胶囊形
        Func<bool, bool, Brush> bg = kind switch
        {
            ButtonKind.Primary => (hover, pressed) => pressed ? DP.B(DP.AccentPressed) : hover ? Mix(DP.Accent, new DPColor(0xFFFFFF, 0xFFFFFF), 0.08) : DP.B(DP.Accent),
            ButtonKind.Secondary => (hover, pressed) => Mix(DP.Raised, DP.Ink, pressed ? 0.08 : hover ? 0.04 : 0),
            _ => (hover, pressed) => DP.B(fg.Opacity(pressed ? 0.16 : hover ? 0.09 : 0)),
        };
        Effect? shadow = kind switch
        {
            ButtonKind.Primary => new DropShadowEffect { Color = DP.C(DP.Accent), Opacity = 0.28, BlurRadius = 6, ShadowDepth = 2, Direction = 270 },
            ButtonKind.Secondary => new DropShadowEffect { Color = Colors.Black, Opacity = DP.Dark ? 0.2 : 0.05, BlurRadius = 3, ShadowDepth = 1, Direction = 270 },
            _ => null,
        };
        var b = StyledButton(content, bg, kind == ButtonKind.Secondary ? DP.B(DP.Hairline) : null, radius, new Thickness(px, 0, px, 0), h, shadow);
        AutomationProperties.SetName(b, title);
        if (click != null) b.Click += (_, _) => click();
        return b;
    }

    /// 圆形图标按钮（面板右上角的「设置」）
    public static Button IconButton(string symbol, string help, double size = 28, Action? click = null)
    {
        var ic = Icon(symbol, size * 0.43, DP.Ink2);
        var b = StyledButton(ic, (hover, pressed) => Mix(DP.Surface, DP.Ink, pressed ? 0.10 : hover ? 0.05 : 0), DP.B(DP.Hairline),
                             new CornerRadius(size / 2), new Thickness(0), size);
        b.Width = size; b.Height = size;
        b.ToolTip = help;
        AutomationProperties.SetName(b, help);
        if (click != null) b.Click += (_, _) => click();
        return b;
    }

    // MARK: 卡片

    public static Effect CardShadow(int level = 1)
    {
        double k = level;
        return new DropShadowEffect
        {
            Color = Color.FromRgb(0x3B, 0x2A, 0x1E),
            Opacity = DP.Dark ? 0.30 : 0.09 * k,
            BlurRadius = 10 * k,
            ShadowDepth = 3 * k,
            Direction = 270,
        };
    }

    /// 实心卡片：纸面底色 + 细描边 + 柔和阴影
    public static Border Card(UIElement content, double padding = DP.Space.L) => new()
    {
        Child = content,
        Padding = new Thickness(padding),
        Background = DP.B(DP.Surface),
        BorderBrush = DP.B(DP.Hairline),
        BorderThickness = new Thickness(0.5),
        CornerRadius = new CornerRadius(DP.Radius.L),
        Effect = CardShadow(1),
    };

    /// 玻璃面板：浮在桌面上的一块（托盘面板）。窗口本身开了 Windows 11 的半透明背景（Mica / Acrylic）时，
    /// 面板只铺一层半透明的纸面色（花哨的壁纸上字也看得清）；Windows 10、截图时是不透明的纸面
    public static Border GlassPanel(UIElement content, double padding = DP.Space.L, bool translucent = false) => new()
    {
        Child = content,
        Padding = new Thickness(padding),
        Background = DP.B(translucent ? DP.Surface.Opacity(DP.Dark ? 0.40 : 0.60) : DP.Surface.Opacity(0.94)),
        BorderBrush = DP.B(DP.Hairline),
        BorderThickness = new Thickness(0.5),
        CornerRadius = new CornerRadius(DP.Radius.XL),
    };

    // MARK: 属性条

    /// 属性条：图标 + 名字 …… 数值，下面一根圆头进度条
    public static FrameworkElement StatBar(Stat stat, double value, bool compact = false)
    {
        double v = Math.Clamp(value, 0, 100);
        bool low = stat.Low is { } l && v < l;
        var tint = low ? DP.Brick : stat.Tint;
        var top = new DockPanel { LastChildFill = false };
        var ic = Icon(stat.Symbol, 10, tint); ic.Width = 14; ic.Margin = new Thickness(0, 0, 6, 0);
        top.Children.Add(ic);
        top.Children.Add(Label(stat.Name, DP.Callout, DP.Ink2));
        if (low && stat.LowText is { } lt)
        {
            var tag = new Border
            {
                Child = Label(lt, Fonts.Body(10, FontWeights.SemiBold), tint),
                Padding = new Thickness(5, 1, 5, 1),
                Background = DP.B(tint.Opacity(0.12)),
                CornerRadius = new CornerRadius(8),
                Margin = new Thickness(6, 0, 0, 0),
            };
            top.Children.Add(tag);
        }
        var num = Label(((int)Math.Round(v, MidpointRounding.AwayFromZero)).ToString(), DP.Number, DP.Ink);
        DockPanel.SetDock(num, Dock.Right);
        top.Children.Insert(0, num);
        double h = compact ? 5 : 6;
        var track = new Grid { Height = h, Margin = new Thickness(0, compact ? 4 : 6, 0, 0) };
        track.Children.Add(new Border { Background = DP.B(DP.Ink.Opacity(DP.Dark ? 0.12 : 0.07)), CornerRadius = new CornerRadius(h / 2) });
        var fill = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            CornerRadius = new CornerRadius(h / 2),
            Background = new LinearGradientBrush(DP.C(tint.Opacity(0.75)), DP.C(tint), 0),
        };
        track.Children.Add(fill);
        track.SizeChanged += (_, e) => fill.Width = Math.Max(h, e.NewSize.Width * v / 100);
        var sp = new StackPanel();
        sp.Children.Add(top); sp.Children.Add(track);
        AutomationProperties.SetName(sp, $"{stat.Name} {(int)Math.Round(v, MidpointRounding.AwayFromZero)}");
        return sp;
    }

    // MARK: 标签

    public static Border Chip(string text, string? symbol = null, ChipTone tone = ChipTone.Neutral)
    {
        var c = tone switch
        {
            ChipTone.Accent => DP.AccentText,
            ChipTone.Good => DP.Sage,
            ChipTone.Warn => DP.Amber,
            ChipTone.Bad => DP.Brick,
            _ => DP.Ink,
        };
        var fg = tone == ChipTone.Neutral ? DP.Ink2 : c;
        var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (symbol != null) { var ic = Icon(symbol, 9, fg); ic.Margin = new Thickness(0, 0, 4, 0); sp.Children.Add(ic); }
        sp.Children.Add(Label(text, Fonts.Body(11, FontWeights.Medium), fg));
        return new Border
        {
            Child = sp,
            Padding = new Thickness(8, 0, 8, 0),
            Height = 20,
            Background = DP.B(c.Opacity(tone == ChipTone.Neutral ? 0.08 : 0.13)),
            CornerRadius = new CornerRadius(10),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
    }

    public static (string Text, string Symbol, ChipTone Tone) ChipOf(PetStatus s) => s switch
    {
        PetStatus.OnDesk => (Text.One("ui.petStatus.onDesk"), "circle.fill", ChipTone.Good),
        PetStatus.Sleeping => (Text.One("ui.petStatus.sleeping"), "moon.fill", ChipTone.Neutral),
        PetStatus.Docked => (Text.One("ui.petStatus.docked"), "rectangle.righthalf.inset.filled", ChipTone.Neutral),
        PetStatus.Hidden => (Text.One("ui.petStatus.hidden"), "eye.slash.fill", ChipTone.Neutral),
        PetStatus.Stored => (Text.One("ui.petStatus.stored"), "archivebox.fill", ChipTone.Neutral),
        _ => (Text.One("ui.petStatus.following"), "cursorarrow.motionlines", ChipTone.Good),
    };

    public static bool IsOnDesk(this PetStatus s) => s is PetStatus.OnDesk or PetStatus.Sleeping or PetStatus.Docked or PetStatus.Following;

    static DPColor? Dot(PetStatus s) => s switch
    {
        PetStatus.OnDesk or PetStatus.Docked or PetStatus.Following => DP.Sage,
        PetStatus.Sleeping => DP.Ink3,
        _ => null,
    };

    public static Border StatusChip(PetStatus s) { var (t, sym, tone) = ChipOf(s); return Chip(t, sym, tone); }

    // MARK: 头像

    /// 桌宠头像：照片里抠出的头（内置团子是这套造型的半身像），放在贴纸风的淡色圆底上；右下角一个状态小圆点（和 Mac DPAvatar 一样）
    public static FrameworkElement Avatar(ImageSource? image, double size = 44, PetStatus? status = null)
    {
        var g = new Grid { Width = size, Height = size };
        var circle = new Border
        {
            CornerRadius = new CornerRadius(size / 2),
            Background = DP.B(StickerPanelView.Pal.Avatar),
            ClipToBounds = true,
        };
        if (image != null)
        {
            var img = new Image { Source = image, Stretch = Stretch.Uniform, Margin = new Thickness(size * 0.025), RenderTransform = new TranslateTransform(0, size * 0.03) };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            circle.Child = img;
            circle.Clip = new EllipseGeometry(new Point(size / 2, size / 2), size / 2, size / 2);
        }
        else circle.Child = Icon("pawprint.fill", size * 0.38, DP.AccentText);
        g.Children.Add(circle);
        if (status is { } st && Dot(st) is { } dot)
        {
            double d = size * 0.24;
            g.Children.Add(new Border
            {
                Width = d, Height = d,
                CornerRadius = new CornerRadius(d / 2),
                Background = DP.B(dot),
                BorderBrush = DP.B(DP.Surface),
                BorderThickness = new Thickness(Math.Max(1.5, size * 0.045)),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, size * 0.02, size * 0.02),
            });
        }
        return g;
    }

    // MARK: 设置行

    /// 设置里的一行：带颜色底的图标 + 标题 + 说明 + 右边的控件
    public static FrameworkElement SettingRow(string title, string? detail, string symbol, UIElement? accessory, DPColor? tint = null)
    {
        var t = tint ?? DP.AccentText;
        var dock = new DockPanel { Margin = new Thickness(0, 6, 0, 6) };
        var ic = new Border
        {
            Width = 28, Height = 28,
            CornerRadius = new CornerRadius(8),
            Background = DP.B(t.Opacity(0.14)),
            Child = Icon(symbol, 12, t),
            Margin = new Thickness(0, 0, DP.Space.M, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        DockPanel.SetDock(ic, Dock.Left);
        dock.Children.Add(ic);
        if (accessory != null)
        {
            var acc = new ContentControl { Content = accessory, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(DP.Space.S, 0, 0, 0), Focusable = false };
            DockPanel.SetDock(acc, Dock.Right);
            dock.Children.Add(acc);
        }
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(Label(title, DP.BodyText, DP.Ink));
        if (detail != null) { var d = Label(detail, DP.Callout, DP.Ink3, wrap: true, maxLines: 9); d.Margin = new Thickness(0, 2, 0, 0); texts.Children.Add(d); }
        dock.Children.Add(texts);
        return dock;
    }

    /// 开关（强调色）
    public static ToggleButton Toggle(string label, bool on, Action<bool>? changed = null)
    {
        var tb = new ToggleButton { IsChecked = on, Width = 34, Height = 20, Cursor = Cursors.Hand };
        var tpl = new ControlTemplate(typeof(ToggleButton));
        var track = new FrameworkElementFactory(typeof(Border), "track");
        track.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
        track.SetValue(Border.BackgroundProperty, DP.B(DP.Ink.Opacity(DP.Dark ? 0.25 : 0.18)));
        var knob = new FrameworkElementFactory(typeof(Border), "knob");
        knob.SetValue(FrameworkElement.WidthProperty, 16.0);
        knob.SetValue(FrameworkElement.HeightProperty, 16.0);
        knob.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        knob.SetValue(Border.BackgroundProperty, Brushes.White);
        knob.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        knob.SetValue(FrameworkElement.MarginProperty, new Thickness(2));
        knob.SetValue(UIElement.EffectProperty, new DropShadowEffect { Opacity = 0.2, BlurRadius = 2, ShadowDepth = 0.5, Direction = 270 });
        track.AppendChild(knob);
        tpl.VisualTree = track;
        var onT = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
        onT.Setters.Add(new Setter(Border.BackgroundProperty, DP.B(DP.Accent), "track"));
        onT.Setters.Add(new Setter(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right, "knob"));
        var dis = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        dis.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45, "track"));
        // 描边在轨道内侧。静态高亮不会改变开关位置或缩小命中区。
        var over = ButtonFeedback.WhenEnabled(UIElement.IsMouseOverProperty);
        Brush edge = SystemParameters.HighContrast ? SystemColors.HighlightBrush : DP.B(DP.AccentText);
        over.Setters.Add(new Setter(Border.BorderBrushProperty, edge, "track"));
        over.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1), "track"));
        over.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(1), "knob"));
        var down = ButtonFeedback.WhenEnabled(ButtonBase.IsPressedProperty);
        down.Setters.Add(new Setter(Border.BorderBrushProperty, edge, "track"));
        down.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(2), "track"));
        down.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(0), "knob"));
        tpl.Triggers.Add(onT); tpl.Triggers.Add(over); tpl.Triggers.Add(down); tpl.Triggers.Add(dis);
        tb.Template = tpl;
        tb.FocusVisualStyle = FocusRing(new CornerRadius(10));
        AutomationProperties.SetName(tb, label);
        if (changed != null) { tb.Checked += (_, _) => changed(true); tb.Unchecked += (_, _) => changed(false); }
        return tb;
    }

    // MARK: 其它

    /// 快捷键：Win Alt H 一个个小键帽
    public static StackPanel KeyCaps(IEnumerable<string> keys)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var k in keys)
        {
            sp.Children.Add(new Border
            {
                Child = Label(k, Fonts.Body(11, FontWeights.Medium), DP.Ink2),
                MinWidth = 18, MinHeight = 18,
                Padding = new Thickness(4, 0, 4, 0),
                Margin = new Thickness(0, 0, 3, 0),
                Background = DP.B(DP.Raised),
                BorderBrush = DP.B(DP.Hairline),
                BorderThickness = new Thickness(0.5),
                CornerRadius = new CornerRadius(5),
                Effect = new DropShadowEffect { Opacity = 0.08, BlurRadius = 0, ShadowDepth = 1, Direction = 270 },
            });
            ((TextBlock)((Border)sp.Children[^1]).Child).HorizontalAlignment = HorizontalAlignment.Center;
            ((TextBlock)((Border)sp.Children[^1]).Child).VerticalAlignment = VerticalAlignment.Center;
        }
        return sp;
    }

    /// 区块标题：风格标题字 + 一行灰色说明
    public static StackPanel SectionHeader(string title, string? detail = null)
    {
        var sp = new StackPanel();
        sp.Children.Add(Label(title, DP.Title, DP.Ink));
        if (detail != null) { var d = Label(detail, DP.Callout, DP.Ink3, wrap: true, maxLines: 9); d.Margin = new Thickness(0, 3, 0, 0); sp.Children.Add(d); }
        return sp;
    }

    /// 细分隔线
    /// 能上下滚的区域：细滚动条（和 Windows 11 自己的一样细、圆头，颜色跟风格），没有上下箭头
    public static ScrollViewer Scroll(UIElement content)
    {
        var sv = new ScrollViewer
        {
            Content = content,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
        };
        sv.Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), SlimScrollBar());
        return sv;
    }

    // 动态 XAML 的属性值需要转义。轨道子按钮由读屏器单独访问。
    static string TrackLabel(string key) => System.Security.SecurityElement.Escape(Text.One(key));
    static string PageUpLabel => TrackLabel("win.ui.pageUp");
    static string PageDownLabel => TrackLabel("win.ui.pageDown");
    internal static string DecreaseLabel => TrackLabel("win.ui.decrease");
    internal static string IncreaseLabel => TrackLabel("win.ui.increase");

    static Style SlimScrollBar()
    {
        // 滑块：平时细细一条，鼠标移上去变粗、变深；点轨道空白处翻一页（和系统一样）；没有上下箭头
        string Hex(DPColor c) { var x = DP.C(c); return $"#{x.A:X2}{x.R:X2}{x.G:X2}{x.B:X2}"; }
        string xaml = $"""
            <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                   TargetType="ScrollBar">
              <Setter Property="Width" Value="12"/>
              <Setter Property="MinWidth" Value="12"/>
              <Setter Property="Template">
                <Setter.Value>
                  <ControlTemplate TargetType="ScrollBar">
                    <Border Background="Transparent" Padding="0,3,0,3">
                      <Track x:Name="PART_Track" IsDirectionReversed="True">
                        <Track.DecreaseRepeatButton>
                          <RepeatButton Command="ScrollBar.PageUpCommand" Focusable="False" AutomationProperties.Name="{UI.PageUpLabel}">
                            <RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate></RepeatButton.Template>
                          </RepeatButton>
                        </Track.DecreaseRepeatButton>
                        <Track.Thumb>
                          <Thumb>
                            <Thumb.Template>
                              <ControlTemplate TargetType="Thumb">
                                <Border x:Name="bd" Width="4" CornerRadius="2" HorizontalAlignment="Center" Background="{Hex(DP.Ink3.Opacity(0.45))}"/>
                                <ControlTemplate.Triggers>
                                  <Trigger Property="IsMouseOver" Value="True">
                                    <Setter TargetName="bd" Property="Width" Value="7"/>
                                    <Setter TargetName="bd" Property="CornerRadius" Value="3.5"/>
                                    <Setter TargetName="bd" Property="Background" Value="{Hex(DP.Ink3.Opacity(0.75))}"/>
                                  </Trigger>
                                  <Trigger Property="IsDragging" Value="True">
                                    <Setter TargetName="bd" Property="Width" Value="7"/>
                                    <Setter TargetName="bd" Property="CornerRadius" Value="3.5"/>
                                    <Setter TargetName="bd" Property="Background" Value="{Hex(DP.Ink3)}"/>
                                  </Trigger>
                                </ControlTemplate.Triggers>
                              </ControlTemplate>
                            </Thumb.Template>
                          </Thumb>
                        </Track.Thumb>
                        <Track.IncreaseRepeatButton>
                          <RepeatButton Command="ScrollBar.PageDownCommand" Focusable="False" AutomationProperties.Name="{UI.PageDownLabel}">
                            <RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate></RepeatButton.Template>
                          </RepeatButton>
                        </Track.IncreaseRepeatButton>
                      </Track>
                    </Border>
                  </ControlTemplate>
                </Setter.Value>
              </Setter>
            </Style>
            """;
        return (Style)System.Windows.Markup.XamlReader.Parse(xaml);
    }

    public static Border Divider() => new() { Height = 0.5, Background = DP.B(DP.Hairline), SnapsToDevicePixels = true };

    /// 快捷操作方块（托盘面板里的「投喂」「睡觉」「叫回来」……）
    public static Button ActionTile(string title, string symbol, DPColor? tint = null, IEnumerable<string>? keys = null, Action? click = null)
    {
        var t = tint ?? DP.AccentText;
        var dock = new DockPanel { LastChildFill = true };
        var ic = new Border
        {
            Width = 24, Height = 24, CornerRadius = new CornerRadius(7),
            Background = DP.B(t.Opacity(0.14)), Child = Icon(symbol, 12, t),
            Margin = new Thickness(0, 0, 8, 0),
        };
        DockPanel.SetDock(ic, Dock.Left);
        dock.Children.Add(ic);
        if (keys != null)
        {
            var k = Label(string.Join("+", keys), Fonts.Body(10, FontWeights.Medium), DP.Ink3);
            k.VerticalAlignment = VerticalAlignment.Center;
            k.Margin = new Thickness(4, 0, 0, 0);
            DockPanel.SetDock(k, Dock.Right);
            dock.Children.Add(k);
        }
        var label = Label(title, Fonts.Body(12, FontWeights.Medium), DP.Ink);
        label.VerticalAlignment = VerticalAlignment.Center;
        dock.Children.Add(label);
        var b = StyledButton(dock, (hover, pressed) => DP.B(DP.Raised.Opacity(DP.Dark ? 0.55 : hover ? 0.95 : 0.7)), DP.B(DP.Hairline),
                             new CornerRadius(DP.Radius.M), new Thickness(8, 0, 8, 0), 38);
        b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        b.Height = 38;
        AutomationProperties.SetName(b, title);
        if (click != null) b.Click += (_, _) => click();
        return b;
    }

    /// 两三个选项排成一排，选中的那个浮起来（和 Mac 版 DPSegmented 一样）
    public static Border Segmented<T>(IReadOnlyList<T> options, T selection, Func<T, string> title, Action<T>? pick = null, string? label = null)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var o in options)
        {
            bool on = EqualityComparer<T>.Default.Equals(o, selection);
            var text = Label(title(o), Fonts.Body(12, on ? FontWeights.SemiBold : FontWeights.Normal), on ? DP.Ink : DP.Ink2);
            var b = StyledButton(text, (hover, pressed) => on ? DP.B(DP.Raised) : DP.B(DP.Ink.Opacity(hover ? 0.05 : 0)), null,
                                 new CornerRadius(DP.Radius.S - 1), new Thickness(10, 0, 10, 0), 24,
                                 on ? new DropShadowEffect { Opacity = DP.Dark ? 0.3 : 0.1, BlurRadius = 3, ShadowDepth = 1, Direction = 270 } : null);
            b.Height = 24;
            b.Margin = new Thickness(sp.Children.Count == 0 ? 0 : 2, 0, 0, 0);
            AutomationProperties.SetName(b, title(o));
            if (on) AutomationProperties.SetItemStatus(b, Text.One("win.ui.selected"));
            if (pick != null) b.Click += (_, _) => pick(o);
            sp.Children.Add(b);
        }
        var box = new Border
        {
            Child = sp,
            Padding = new Thickness(2),
            Background = DP.B(DP.Ink.Opacity(0.07)),
            CornerRadius = new CornerRadius(DP.Radius.S + 1),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        if (label != null) AutomationProperties.SetName(box, label);
        return box;
    }

    /// 全部桌宠「显示 | 隐藏」：两个都摆出来，现在是哪个就高亮，点另一个切换；后面跟着快捷键
    public static StackPanel ShowHideSwitch(bool concealed, IEnumerable<string>? keys, Action? toggle = null)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        string[] opts = ["show", "hide"];
        sp.Children.Add(Segmented(opts, concealed ? "hide" : "show", o => Text.One($"ui.showHide.{o}"),
                                  o => { if ((o == "hide") != concealed) toggle?.Invoke(); }, Text.One("ui.showHide.label")));
        AutomationProperties.SetItemStatus(sp.Children[0], Text.One(concealed ? "ui.showHide.value.hidden" : "ui.showHide.value.shown"));
        if (keys != null)
        {
            var k = Label(string.Join("+", keys), Fonts.Body(11, FontWeights.Medium), DP.Ink3);
            k.VerticalAlignment = VerticalAlignment.Center;
            k.Margin = new Thickness(8, 0, 0, 0);
            k.ToolTip = Text.One("ui.showHide.keysHelp");
            AutomationProperties.SetName(k, Text.One("ui.showHide.keysLabel", ("按键", k.Text)));
            sp.Children.Add(k);
        }
        return sp;
    }

    /// 一只桌宠「在桌面 | 跟鼠标」
    public static Border FollowSwitch(bool following, Action? toggle = null)
    {
        string[] opts = ["desk", "follow"];
        var group = Segmented(opts, following ? "follow" : "desk", o => Text.One($"ui.followSwitch.{o}"),
                         o => { if ((o == "follow") != following) toggle?.Invoke(); }, Text.One("ui.followSwitch.label"));
        AutomationProperties.SetItemStatus(group, Text.One(following ? "ui.followSwitch.value.following" : "ui.followSwitch.value.desk"));
        return group;
    }
}
