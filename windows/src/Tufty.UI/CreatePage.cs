using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Tufty.Core;

namespace Tufty.UI;

/// 新建桌宠向导（和 Mac 版 DPCreatePage 一样）：照片 → 修图 → 头部 →（造型）→ 名字和性格。
/// 换了一步才整页重搭；同一步里的变化（笔刷每一下、拖头部框）只更新那一步自己，不然拖动会断
public sealed class CreatePage
{
    readonly CreateModel m;
    readonly Grid root = new();
    readonly Border header = new(), body = new(), footer = new(), overlay = new();
    CreateStep? shownStep;
    IStepView? step;

    public CreatePage(CreateModel model)
    {
        m = model;
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(body, 1); Grid.SetRow(footer, 2); Grid.SetRowSpan(overlay, 3);
        body.Padding = new Thickness(28, DP.Space.L, 28, DP.Space.L);
        root.Children.Add(header); root.Children.Add(body); root.Children.Add(footer); root.Children.Add(overlay);
        m.Changed += Refresh;
        Rebuild();
    }

    public FrameworkElement View => root;

    /// 换风格：整页重搭
    public void Rebuild()
    {
        shownStep = null;
        footerState = null;
        root.Background = Sticker.Paper();
        Refresh();
    }

    (CreateStep, bool, bool, string?, string?)? footerState;
    void RefreshFooter()
    {
        var current = (m.Step, m.Finishing, m.CanAdvance, m.Blocker, m.Error);
        if (footerState == current) return;
        footerState = current;
        footer.Child = Footer();
    }

    void Refresh()
    {
        body.IsEnabled = !m.Finishing;
        if (shownStep != m.Step)
        {
            shownStep = m.Step;
            header.Child = Header();
            step = m.Step switch
            {
                CreateStep.Photo => new PhotoView(m),
                CreateStep.TouchUp => new TouchUpView(m),
                CreateStep.Head => new HeadView(m),
                CreateStep.Outfit => new OutfitView(m),
                _ => new IdentityView(m),
            };
            body.Child = step.View;
            if (step is IdentityView iv) iv.Footer = RefreshFooter;
        }
        else step?.Update();
        RefreshFooter();
        if (m.ConfirmingCancel == (overlay.Child != null)) return;
        overlay.Child = m.ConfirmingCancel ? ConfirmCard() : null;
        overlay.Background = m.ConfirmingCancel ? DP.B(new DPColor(0x000000, 0x000000, DP.Dark ? 0.45 : 0.25)) : null;
    }

    // MARK: 顶部：标题 + 步骤条

    FrameworkElement Header()
    {
        var sp = new StackPanel { Margin = new Thickness(28, 22, 28, 0), HorizontalAlignment = HorizontalAlignment.Center };
        var t = UI.Label(m.EditTarget is { } e ? Text.One("create.title.edit", ("名字", e.Name)) : Text.One("create.title.new"), DP.Title, DP.Ink);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        sp.Children.Add(t);
        if (m.Steps.Count > 1)
        {
            var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, DP.Space.M, 0, 0) };
            for (int i = 0; i < m.Steps.Count; i++)
            {
                if (i > 0)
                    bar.Children.Add(new Border
                    {
                        Width = 26, Height = 2, CornerRadius = new CornerRadius(1), Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center,
                        Background = DP.B(i <= m.Index ? DP.Accent.Opacity(0.55) : DP.Hairline),
                    });
                bar.Children.Add(StepPill(i));
            }
            sp.Children.Add(bar);
        }
        return sp;
    }

    FrameworkElement StepPill(int i)
    {
        var s = m.Steps[i];
        bool done = i < m.Index, current = i == m.Index;
        var dot = new Grid { Width = 20, Height = 20 };
        dot.Children.Add(new Ellipse
        {
            Fill = current ? DP.B(DP.Accent) : done ? DP.B(DP.AccentSoft) : Brushes.Transparent,
            Stroke = !done && !current ? DP.B(DP.Ink3.Opacity(0.6)) : null,
            StrokeThickness = 1,
        });
        FrameworkElement mark = done ? UI.Icon("checkmark", 10, DP.AccentText)
            : UI.Label($"{i + 1}", Fonts.Body(11, FontWeights.SemiBold, tabular: true), current ? DP.OnAccent : DP.Ink3);
        mark.HorizontalAlignment = HorizontalAlignment.Center; mark.VerticalAlignment = VerticalAlignment.Center;
        dot.Children.Add(mark);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(dot);
        var t = UI.Label(s.Title(), Fonts.Body(12, current ? FontWeights.SemiBold : FontWeights.Medium), done || current ? DP.Ink : DP.Ink3);
        t.Margin = new Thickness(6, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(t);
        var pill = new Border { Child = row, Padding = new Thickness(4, 3, 8, 3), CornerRadius = new CornerRadius(13), Background = Brushes.Transparent };
        AutomationProperties.SetName(pill, Text.One("create.stepBar.a11y", ("步数", $"{i + 1}"), ("步骤", s.Title())));
        if (!done) return pill;
        // 只能点回走过的步骤
        pill.Cursor = Cursors.Hand;
        pill.MouseEnter += (_, _) => pill.Background = DP.B(DP.Ink.Opacity(0.05));
        pill.MouseLeave += (_, _) => pill.Background = Brushes.Transparent;
        pill.MouseLeftButtonUp += (_, _) => m.Jump(s);
        return pill;
    }

    // MARK: 页脚

    FrameworkElement Footer()
    {
        var dock = new DockPanel { Margin = new Thickness(28, DP.Space.M + 2, 28, DP.Space.M + 2) };
        var cancel = UI.Button(Text.One("create.footer.cancel"), ButtonKind.Ghost, click: m.RequestCancel);
        cancel.IsEnabled = !m.Finishing;
        DockPanel.SetDock(cancel, Dock.Left);
        dock.Children.Add(cancel);

        var right = new StackPanel { Orientation = Orientation.Horizontal };
        if (!m.IsFirst)
        {
            var back = UI.Button(Text.One("create.footer.back"), ButtonKind.Secondary, click: m.Back);
            back.IsEnabled = !m.Finishing;
            back.Margin = new Thickness(0, 0, DP.Space.M, 0);
            right.Children.Add(back);
        }
        string primary = !m.IsLast ? Text.One("create.footer.next")
            : m.Finishing ? Text.One(m.IsEditing ? "create.footer.saving" : "create.footer.generating")
            : Text.One(m.IsEditing ? "create.footer.save" : "create.footer.done");
        var next = UI.Button(primary, ButtonKind.Primary, click: m.Next);
        next.MinWidth = 64;
        next.IsEnabled = m.CanAdvance;
        right.Children.Add(next);
        DockPanel.SetDock(right, Dock.Right);
        dock.Children.Add(right);

        string? problem = m.Blocker ?? (m.Step == CreateStep.Photo ? null : m.Error);
        // 一行放不下就省略（DockPanel 才会把剩下的宽度交给文字，StackPanel 不会）
        var hint = new DockPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(DP.Space.M, 0, DP.Space.M, 0) };
        var c = problem == null ? DP.Ink3 : DP.AccentText;
        var ic = UI.Icon(problem == null ? "lightbulb" : "exclamationmark.circle", 11, c);
        ic.Margin = new Thickness(0, 0, 5, 0);
        ic.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(ic, Dock.Left);
        hint.Children.Add(ic);
        var ht = UI.Label(problem ?? m.Step.Hint(), DP.Caption, c);
        ht.VerticalAlignment = VerticalAlignment.Center;
        ht.TextTrimming = TextTrimming.CharacterEllipsis;
        ht.TextWrapping = TextWrapping.NoWrap;
        ht.ToolTip = problem ?? m.Step.Hint();
        hint.Children.Add(ht);
        dock.Children.Add(hint);

        var g = new Grid { Background = DP.B(DP.Surface) };
        g.Children.Add(dock);
        g.Children.Add(new Border { Height = 0.5, Background = DP.B(DP.Hairline), VerticalAlignment = VerticalAlignment.Top });
        return g;
    }

    // MARK: 「要放弃吗？」

    FrameworkElement ConfirmCard()
    {
        bool edit = m.IsEditing;
        var sp = new StackPanel { Width = 340 };
        sp.Children.Add(UI.Label(Text.One(edit ? "create.cancel.confirm.title.edit" : "create.cancel.confirm.title.new"), DP.Headline, DP.Ink, wrap: true, maxLines: 2));
        var msg = UI.Label(Text.One(edit ? "create.cancel.confirm.message.edit" : "create.cancel.confirm.message.new"), DP.Callout, DP.Ink2, wrap: true, maxLines: 4);
        msg.Margin = new Thickness(0, 6, 0, 0);
        sp.Children.Add(msg);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, DP.Space.L, 0, 0) };
        var keep = UI.Button(Text.One("create.cancel.confirm.keep"), ButtonKind.Secondary, click: () => { m.ConfirmingCancel = false; Refresh(); });
        keep.Margin = new Thickness(0, 0, 8, 0);
        keep.IsDefault = true;
        row.Children.Add(keep);
        var drop = UI.Button(Text.One(edit ? "create.cancel.confirm.discard.edit" : "create.cancel.confirm.discard.new"), ButtonKind.Destructive, click: () => { m.ConfirmingCancel = false; m.OnClose(); });
        row.Children.Add(drop);
        sp.Children.Add(row);
        var card = UI.Card(sp, DP.Space.L);
        card.HorizontalAlignment = HorizontalAlignment.Center;
        card.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(card, Text.One(edit ? "create.cancel.confirm.title.edit" : "create.cancel.confirm.title.new"));
        return card;
    }

    /// 自测用：「要放弃吗？」里点「继续」
    public void KeepEditing() { m.ConfirmingCancel = false; Refresh(); }

    // MARK: 键盘（窗口转过来）：回车下一步，[ ] 笔刷大小，Ctrl+Z 撤销，Ctrl+Shift+Z / Ctrl+Y 重做，Esc 取消

    public bool HandleKey(Key key, ModifierKeys mods, bool typing)
    {
        if (m.ConfirmingCancel)
        {
            if (key == Key.Escape) { KeepEditing(); return true; }
            return false;
        }
        bool ctrl = mods.HasFlag(ModifierKeys.Control), shift = mods.HasFlag(ModifierKeys.Shift);
        switch (key)
        {
            case Key.Escape: m.RequestCancel(); return true;
            case Key.Enter when !typing || m.Step == CreateStep.Identity: m.Next(); return true;
        }
        if (typing || m.Step != CreateStep.TouchUp) return false;
        switch (key)
        {
            case Key.OemOpenBrackets: m.NudgeBrush(false); return true;
            case Key.OemCloseBrackets: m.NudgeBrush(true); return true;
            case Key.Z when ctrl && shift:
            case Key.Y when ctrl: m.Redo(); return true;
            case Key.Z when ctrl: m.Undo(); return true;
        }
        return false;
    }

    // MARK: 各步共用

    interface IStepView
    {
        FrameworkElement View { get; }
        void Update();
    }

    /// 左边一大块 + 右边一栏
    static Grid TwoColumns(FrameworkElement main, FrameworkElement side, double sideWidth)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(DP.Space.XL) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(sideWidth) });
        g.Children.Add(main);
        Grid.SetColumn(side, 2);
        g.Children.Add(side);
        return g;
    }

    /// 转圈（在忙）
    static FrameworkElement Spinner(double size = 22, DPColor? color = null)
    {
        var arc = new Path
        {
            Data = Geometry.Parse($"M {size / 2},1.5 A {size / 2 - 1.5},{size / 2 - 1.5} 0 1 1 1.5,{size / 2}"),
            Stroke = DP.B(color ?? DP.Ink3), StrokeThickness = 2.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            Width = size, Height = size, RenderTransformOrigin = new Point(0.5, 0.5),
        };
        var rot = new RotateTransform();
        arc.RenderTransform = rot;
        rot.BeginAnimation(RotateTransform.AngleProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9)) { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
        AutomationProperties.SetName(arc, "…");
        return arc;
    }

    /// 照片底下的棋盘格（透明的地方看得出来是透明）
    static Brush Checker()
    {
        var a = DP.C(DP.Surface);
        var b = DP.C(DP.Ink.Opacity(DP.Dark ? 0.10 : 0.06));
        var g = new DrawingGroup();
        g.Children.Add(new GeometryDrawing(new SolidColorBrush(a), null, new RectangleGeometry(new Rect(0, 0, 20, 20))));
        var sq = new GeometryGroup();
        sq.Children.Add(new RectangleGeometry(new Rect(0, 0, 10, 10)));
        sq.Children.Add(new RectangleGeometry(new Rect(10, 10, 10, 10)));
        g.Children.Add(new GeometryDrawing(new SolidColorBrush(b), null, sq));
        var br = new DrawingBrush(g) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 20, 20), ViewportUnits = BrushMappingMode.Absolute };
        br.Freeze();
        return br;
    }

    /// 照片放在一块圆角区域里，按比例缩放、居中；上面叠一层（笔刷、头部框）用同一个 fit 坐标
    sealed class PhotoFrame : Border
    {
        public readonly Canvas Layer = new() { Background = Brushes.Transparent, ClipToBounds = true };
        readonly Rectangle checker = new();
        readonly Image image = new() { Stretch = Stretch.Fill };
        readonly Grid busy = new() { Visibility = Visibility.Collapsed };
        Size size = new(3, 4);
        public Rect Fit { get; private set; }
        public event Action? FitChanged;

        public PhotoFrame()
        {
            CornerRadius = new CornerRadius(DP.Radius.L);
            Background = DP.B(DP.Surface);
            BorderBrush = DP.B(DP.Hairline);
            BorderThickness = new Thickness(0.5);
            ClipToBounds = true;
            checker.Fill = Checker();
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            busy.Children.Add(Spinner());
            var g = new Grid();
            var c = new Canvas();
            c.Children.Add(checker);
            c.Children.Add(image);
            g.Children.Add(c);
            g.Children.Add(Layer);
            g.Children.Add(busy);
            Child = g;
            SizeChanged += (_, _) => Relayout();
        }

        public void Set(Size imageSize, ImageSource? img, bool isBusy)
        {
            size = imageSize;
            image.Source = img;
            busy.Visibility = isBusy ? Visibility.Visible : Visibility.Collapsed;
            Relayout();
        }

        void Relayout()
        {
            var inner = new Size(Math.Max(0, ActualWidth - 24), Math.Max(0, ActualHeight - 24));
            var fit = CreateModel.FitRect(size, inner);
            if (fit.IsEmpty) return;
            fit.Offset(12, 12);
            foreach (var e in new FrameworkElement[] { checker, image })
            {
                Canvas.SetLeft(e, fit.X); Canvas.SetTop(e, fit.Y);
                e.Width = fit.Width; e.Height = fit.Height;
            }
            if (fit != Fit) { Fit = fit; FitChanged?.Invoke(); }
        }
    }

    // MARK: 1 照片

    sealed class PhotoView : IStepView
    {
        readonly CreateModel m;
        readonly Border zone = new();
        public FrameworkElement View { get; }

        public PhotoView(CreateModel m)
        {
            this.m = m;
            zone.AllowDrop = true;
            zone.DragEnter += (_, e) => Target(e, true);
            zone.DragOver += (_, e) => { e.Effects = PhotoDrop.Accepts(e.Data) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
            zone.DragLeave += (_, _) => Highlight(false);
            zone.Drop += (_, e) =>
            {
                Highlight(false);
                if (PhotoDrop.Receive(e.Data) is { } path) m.Load(path);
            };
            View = TwoColumns(zone, Tips(), 232);
            Update();
        }

        void Target(DragEventArgs e, bool on) { if (PhotoDrop.Accepts(e.Data)) Highlight(on); }

        Rectangle? dash;
        void Highlight(bool on)
        {
            if (dash == null) return;
            dash.Stroke = DP.B(on ? DP.Accent : DP.Ink3.Opacity(0.5));
            dash.StrokeThickness = on ? 2 : 1.2;
            dash.Fill = DP.B(on ? DP.AccentSoft : DP.Surface);
        }

        public void Update()
        {
            var g = new Grid();
            dash = new Rectangle
            {
                RadiusX = DP.Radius.L, RadiusY = DP.Radius.L, StrokeThickness = 1.2, StrokeDashArray = [7 / 1.2, 5 / 1.2],
                Stroke = DP.B(DP.Ink3.Opacity(0.5)), Fill = DP.B(DP.Surface),
            };
            g.Children.Add(dash);
            g.Children.Add(m.Photo is { } p ? Chosen(p) : Empty());
            zone.Child = g;
        }

        FrameworkElement Empty()
        {
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(DP.Space.XL) };
            var ic = UI.Icon("photo.on.rectangle.angled", 44, DP.AccentText);
            ic.HorizontalAlignment = HorizontalAlignment.Center;
            sp.Children.Add(ic);
            sp.Children.Add(Centered(UI.Label(Text.One("create.photo.drop.title"), DP.Headline, DP.Ink), DP.Space.M));
            sp.Children.Add(Centered(UI.Label(Text.One("create.photo.drop.formats"), DP.Callout, DP.Ink3), DP.Space.M));
            var b = UI.Button(Text.One("create.photo.choose"), ButtonKind.Primary, ButtonSize.Large, () => m.PickPhoto());
            sp.Children.Add(Centered(b, DP.Space.M + 4));
            if (m.Error is { } e) sp.Children.Add(Centered(ErrorLabel(e), DP.Space.M));
            return sp;
        }

        FrameworkElement Chosen(string path)
        {
            var g = new Grid { Margin = new Thickness(DP.Space.L) };
            g.RowDefinitions.Add(new RowDefinition());
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var img = new Image { Stretch = Stretch.Uniform };
            img.Loaded += async (_, _) =>
            {
                var thumb = await Task.Run(() => PhotoThumb.Load(path, 720));
                if (img.IsLoaded && m.Photo == path) img.Source = thumb;
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            // 照片和「正在找人」那层放在同一个格子里：格子跟着照片一样大
            var holder = new Grid { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            holder.Children.Add(img);
            if (m.Analyzing)
            {
                var shade = new Border { Background = DP.B(new DPColor(0, 0, 0.35)) };
                var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                var sp1 = Spinner(26, new DPColor(0xFFFFFF, 0xFFFFFF));
                sp1.HorizontalAlignment = HorizontalAlignment.Center;
                sp.Children.Add(sp1);
                sp.Children.Add(Centered(UI.Label(Text.One("create.photo.analyzing"), DP.Callout, new DPColor(0xFFFFFF, 0xFFFFFF)), 8));
                shade.Child = sp;
                holder.Children.Add(shade);
            }
            holder.Clip = null;
            var rounded = new Border { Child = holder, CornerRadius = new CornerRadius(DP.Radius.M), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            rounded.SizeChanged += (_, e) => rounded.Clip = new RectangleGeometry(new Rect(e.NewSize), DP.Radius.M, DP.Radius.M);
            g.Children.Add(rounded);
            if (m.Error is { } e) { var el = Centered(ErrorLabel(e), DP.Space.M); Grid.SetRow(el, 1); g.Children.Add(el); }
            var change = UI.Button(Text.One("create.photo.change"), ButtonKind.Secondary, ButtonSize.Small, () => m.PickPhoto());
            change.IsEnabled = !m.Analyzing;
            var c = Centered(change, DP.Space.M);
            Grid.SetRow(c, 2);
            g.Children.Add(c);
            return g;
        }

        static FrameworkElement ErrorLabel(string e)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = UI.Icon("exclamationmark.triangle.fill", 12, DP.Brick);
            ic.Margin = new Thickness(0, 0, 6, 0);
            sp.Children.Add(ic);
            sp.Children.Add(UI.Label(e, DP.Callout, DP.Brick));
            return sp;
        }

        static FrameworkElement Tips()
        {
            var sp = new StackPanel();
            sp.Children.Add(UI.Label(Text.One("create.photo.tips.title"), DP.Headline, DP.Ink));
            foreach (var (sym, key) in new[] { ("face.smiling", "clear"), ("figure.stand", "body"), ("person.2", "group"), ("lock.fill", "local") })
            {
                var row = new DockPanel { Margin = new Thickness(0, DP.Space.M, 0, 0) };
                var ic = UI.Icon(sym, 12, DP.AccentText);
                ic.Width = 18; ic.Margin = new Thickness(0, 2, 8, 0); ic.VerticalAlignment = VerticalAlignment.Top;
                DockPanel.SetDock(ic, Dock.Left);
                row.Children.Add(ic);
                row.Children.Add(UI.Label(Text.One($"create.photo.tips.{key}"), DP.Callout, DP.Ink2, wrap: true, maxLines: 6));
                sp.Children.Add(row);
            }
            var card = UI.Card(sp);
            card.VerticalAlignment = VerticalAlignment.Top;
            return card;
        }
    }

    static FrameworkElement Centered(FrameworkElement e, double top)
    {
        e.HorizontalAlignment = HorizontalAlignment.Center;
        e.Margin = new Thickness(0, top, 0, 0);
        return e;
    }

    // MARK: 2 修图

    sealed class TouchUpView : IStepView
    {
        readonly CreateModel m;
        readonly PhotoFrame frame = new();
        readonly Ellipse ring = new() { Stroke = Brushes.White, StrokeThickness = 1.5, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        readonly Ellipse ringDark = new() { Stroke = new SolidColorBrush(Color.FromArgb(140, 0, 0, 0)), StrokeThickness = 0.5, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        readonly TextBlock sign = new() { Foreground = Brushes.White, FontWeight = FontWeights.Bold, FontSize = 10, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        readonly StackPanel tools = new();
        Point? hover;
        public FrameworkElement View { get; }

        public TouchUpView(CreateModel m)
        {
            this.m = m;
            sign.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, Opacity = 0.6, BlurRadius = 2, ShadowDepth = 0 };
            frame.Layer.Children.Add(ring); frame.Layer.Children.Add(ringDark); frame.Layer.Children.Add(sign);
            frame.Layer.Cursor = Cursors.Cross;
            frame.Layer.MouseMove += (_, e) =>
            {
                hover = e.GetPosition(frame.Layer);
                if (m.Stroking) m.StrokeMoved(CreateModel.Normalize(hover.Value, frame.Fit)); else PlaceRing();
            };
            frame.Layer.MouseLeave += (_, _) => { if (!m.Stroking) { hover = null; PlaceRing(); } };
            frame.Layer.MouseLeftButtonDown += (_, e) =>
            {
                hover = e.GetPosition(frame.Layer);
                frame.Layer.CaptureMouse();
                m.StrokeBegan(CreateModel.Normalize(hover.Value, frame.Fit));
                e.Handled = true;
            };
            frame.Layer.MouseLeftButtonUp += (_, _) => { frame.Layer.ReleaseMouseCapture(); m.StrokeEnded(); };
            frame.Layer.LostMouseCapture += (_, _) => { if (m.Stroking) m.StrokeEnded(); };
            frame.FitChanged += PlaceRing;
            View = TwoColumns(frame, tools, 220);
            Update();
        }

        void PlaceRing()
        {
            var fit = frame.Fit;
            bool show = hover is { } h && !fit.IsEmpty && Rect.Inflate(fit, 40, 40).Contains(h);
            foreach (var e in new UIElement[] { ring, ringDark, sign }) e.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!show) return;
            double d = m.Brush * Math.Max(fit.Width, fit.Height) * 2;
            foreach (var e in new[] { ring, ringDark })
            {
                e.Width = e.Height = d;
                Canvas.SetLeft(e, hover!.Value.X - d / 2); Canvas.SetTop(e, hover.Value.Y - d / 2);
            }
            sign.Text = m.Erase ? "−" : "+";
            sign.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(sign, hover!.Value.X - sign.DesiredSize.Width / 2); Canvas.SetTop(sign, hover.Value.Y - sign.DesiredSize.Height / 2);
        }

        public void Update()
        {
            frame.Set(m.Editor?.ImageSize ?? new Size(3, 4), m.PreviewImage, m.Editor == null);
            PlaceRing();
            // 工具栏：画的时候不用重搭（按钮的状态等这一笔画完再变）
            if (!m.Stroking) BuildTools();
        }

        void BuildTools()
        {
            tools.Children.Clear();
            tools.Children.Add(UI.Label(Text.One("create.touchUp.tools"), DP.Caption, DP.Ink3));
            var two = new UniformGrid { Columns = 2, Margin = new Thickness(0, 8, 0, 0) };
            var er = ToolTile(Text.One("create.touchUp.erase"), "eraser.fill", m.Erase, () => { m.Erase = true; Update(); });
            er.Margin = new Thickness(0, 0, 5, 0);
            var re = ToolTile(Text.One("create.touchUp.restore"), "paintbrush.pointed.fill", !m.Erase, () => { m.Erase = false; Update(); });
            re.Margin = new Thickness(5, 0, 0, 0);
            two.Children.Add(er); two.Children.Add(re);
            tools.Children.Add(two);

            var head = new DockPanel { Margin = new Thickness(0, DP.Space.L, 0, 0) };
            var keys = new StackPanel { Orientation = Orientation.Horizontal };
            keys.Children.Add(UI.KeyCaps(["["])); keys.Children.Add(UI.KeyCaps(["]"]));
            DockPanel.SetDock(keys, Dock.Right);
            head.Children.Add(keys);
            head.Children.Add(UI.Label(Text.One("create.touchUp.brushSize"), DP.Caption, DP.Ink3));
            tools.Children.Add(head);
            var sizeRow = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            double frac = (m.Brush - CreateModel.BrushMin) / (CreateModel.BrushMax - CreateModel.BrushMin);
            var dot = new Grid { Width = 24, Height = 24, Margin = new Thickness(10, 0, 0, 0) };
            dot.Children.Add(new Ellipse { Fill = DP.B(DP.Ink2), Width = 4 + 18 * frac, Height = 4 + 18 * frac });
            DockPanel.SetDock(dot, Dock.Right);
            sizeRow.Children.Add(dot);
            var slider = BrushSlider(m.Brush, v => { m.Brush = v; Update(); });
            sizeRow.Children.Add(slider);
            tools.Children.Add(sizeRow);

            var ur = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, DP.Space.L, 0, 0) };
            var undo = UI.Button(Text.One("create.touchUp.undo"), ButtonKind.Secondary, ButtonSize.Small, m.Undo, "arrow.uturn.backward");
            undo.IsEnabled = m.CanUndo; undo.ToolTip = "Ctrl+Z";
            var redo = UI.Button(Text.One("create.touchUp.redo"), ButtonKind.Secondary, ButtonSize.Small, m.Redo, "arrow.uturn.forward");
            redo.IsEnabled = m.CanRedo; redo.ToolTip = "Ctrl+Y"; redo.Margin = new Thickness(8, 0, 0, 0);
            ur.Children.Add(undo); ur.Children.Add(redo);
            tools.Children.Add(ur);

            var ghostRow = new DockPanel { Margin = new Thickness(0, DP.Space.L, 0, 0) };
            var tg = UI.Toggle(Text.One("create.touchUp.ghost"), m.Ghost, on => m.Ghost = on);
            DockPanel.SetDock(tg, Dock.Right);
            ghostRow.Children.Add(tg);
            var gl = UI.Label(Text.One("create.touchUp.ghost"), DP.Callout, DP.Ink, wrap: true, maxLines: 2);
            gl.VerticalAlignment = VerticalAlignment.Center;
            gl.Margin = new Thickness(0, 0, 8, 0);
            ghostRow.Children.Add(gl);
            tools.Children.Add(ghostRow);

            var reset = UI.Button(Text.One("create.touchUp.reset"), ButtonKind.Ghost, ButtonSize.Small, m.ResetStrokes, "arrow.counterclockwise");
            reset.IsEnabled = m.CanUndo;
            reset.HorizontalAlignment = HorizontalAlignment.Left;
            reset.Margin = new Thickness(-8, DP.Space.L, 0, 0);
            tools.Children.Add(reset);
        }

        static Button ToolTile(string title, string symbol, bool selected, Action click)
        {
            var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            var ic = UI.Icon(symbol, 18, selected ? DP.AccentText : DP.Ink2);
            ic.HorizontalAlignment = HorizontalAlignment.Center;
            sp.Children.Add(ic);
            var t = UI.Label(title, Fonts.Body(12, selected ? FontWeights.SemiBold : FontWeights.Medium), selected ? DP.AccentText : DP.Ink2);
            t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 6, 0, 0);
            sp.Children.Add(t);
            var bd = new Border
            {
                Child = sp, Padding = new Thickness(4, 12, 4, 12), CornerRadius = new CornerRadius(DP.Radius.M),
                Background = DP.B(selected ? DP.AccentSoft : DP.Surface),
                BorderBrush = DP.B(selected ? DP.Accent : DP.Hairline), BorderThickness = new Thickness(selected ? 1.5 : 0.5),
            };
            var b = new Button { Content = bd, Template = Plain(), Cursor = Cursors.Hand };
            b.Click += (_, _) => click();
            if (!selected)
            {
                b.MouseEnter += (_, _) => { bd.BorderBrush = DP.B(DP.Ink3.Opacity(0.6)); bd.BorderThickness = new Thickness(1); };
                b.MouseLeave += (_, _) => { bd.BorderBrush = DP.B(DP.Hairline); bd.BorderThickness = new Thickness(0.5); };
            }
            AutomationProperties.SetName(b, title);
            if (selected) AutomationProperties.SetItemStatus(b, Text.One("win.ui.selected"));
            return b;
        }
    }

    /// 笔刷大小的滑块（强调色的细条 + 白色圆钮）
    static Slider BrushSlider(double value, Action<double> changed)
    {
        string Hex(DPColor c) { var x = DP.C(c); return $"#{x.A:X2}{x.R:X2}{x.G:X2}{x.B:X2}"; }
        var style = (Style)System.Windows.Markup.XamlReader.Parse($"""
            <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Slider">
              <Setter Property="Template">
                <Setter.Value>
                  <ControlTemplate TargetType="Slider">
                    <Grid Height="20" Background="Transparent">
                      <Border Height="4" CornerRadius="2" Background="{Hex(DP.Ink.Opacity(DP.Dark ? 0.22 : 0.12))}" VerticalAlignment="Center"/>
                      <Track x:Name="PART_Track">
                        <Track.DecreaseRepeatButton>
                          <RepeatButton Command="Slider.DecreaseLarge" Focusable="False" AutomationProperties.Name="{UI.DecreaseLabel}">
                            <RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Height="4" CornerRadius="2" Background="{Hex(DP.Accent)}" VerticalAlignment="Center"/></ControlTemplate></RepeatButton.Template>
                          </RepeatButton>
                        </Track.DecreaseRepeatButton>
                        <Track.Thumb>
                          <Thumb>
                            <Thumb.Template>
                              <ControlTemplate TargetType="Thumb">
                                <Ellipse Width="16" Height="16" Fill="White" Stroke="{Hex(DP.Ink.Opacity(0.18))}" StrokeThickness="0.5">
                                  <Ellipse.Effect><DropShadowEffect Opacity="0.25" BlurRadius="3" ShadowDepth="1" Direction="270"/></Ellipse.Effect>
                                </Ellipse>
                              </ControlTemplate>
                            </Thumb.Template>
                          </Thumb>
                        </Track.Thumb>
                        <Track.IncreaseRepeatButton>
                          <RepeatButton Command="Slider.IncreaseLarge" Focusable="False" AutomationProperties.Name="{UI.IncreaseLabel}">
                            <RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate></RepeatButton.Template>
                          </RepeatButton>
                        </Track.IncreaseRepeatButton>
                      </Track>
                    </Grid>
                  </ControlTemplate>
                </Setter.Value>
              </Setter>
            </Style>
            """);
        var s = new Slider
        {
            Style = style, Minimum = CreateModel.BrushMin, Maximum = CreateModel.BrushMax, Value = value, VerticalAlignment = VerticalAlignment.Center,
            SmallChange = 0.002, LargeChange = 0.01, IsMoveToPointEnabled = true,
        };
        AutomationProperties.SetName(s, Text.One("create.touchUp.brushSize"));
        // 松手（或键盘调完）才通知：拖的时候整栏不重搭
        s.ValueChanged += (_, e) => { if (!s.IsMouseCaptureWithin) changed(e.NewValue); };
        s.LostMouseCapture += (_, _) => changed(s.Value);
        return s;
    }

    // MARK: 3 头部

    sealed class HeadView : IStepView
    {
        enum Grip { Move, TL, TR, BL, BR }
        readonly CreateModel m;
        readonly PhotoFrame frame = new();
        readonly Path shade = new() { Fill = new SolidColorBrush(Color.FromArgb(97, 0, 0, 0)), IsHitTestVisible = false };
        readonly Border box = new() { BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(6), Background = Brushes.Transparent, Cursor = Cursors.SizeAll };
        readonly Border label = new() { CornerRadius = new CornerRadius(9), Padding = new Thickness(6, 2, 6, 2), IsHitTestVisible = false };
        readonly Dictionary<Grip, FrameworkElement> grips = [];
        readonly StackPanel side = new();
        Rect? start;
        Point startPoint;
        Grip dragging;
        public FrameworkElement View { get; }

        public HeadView(CreateModel m)
        {
            this.m = m;
            box.BorderBrush = DP.B(DP.Accent);
            label.Background = DP.B(DP.Accent);
            label.Child = UI.Label(Text.One("create.head.boxLabel"), Fonts.Body(11, FontWeights.SemiBold), DP.OnAccent);
            frame.Layer.Children.Add(shade);
            frame.Layer.Children.Add(box);
            frame.Layer.Children.Add(label);
            Hook(box, Grip.Move);
            foreach (var g in new[] { Grip.TL, Grip.TR, Grip.BL, Grip.BR })
            {
                var dot = new Ellipse { Width = 14, Height = 14, Fill = Brushes.White, Stroke = DP.B(DP.Accent), StrokeThickness = 2, Margin = new Thickness(6) };
                dot.Effect = new System.Windows.Media.Effects.DropShadowEffect { Opacity = 0.25, BlurRadius = 3, ShadowDepth = 1, Direction = 270 };
                // 把手周围多留一点好抓
                var hit = new Grid { Width = 26, Height = 26, Background = Brushes.Transparent, Cursor = g is Grip.TL or Grip.BR ? Cursors.SizeNWSE : Cursors.SizeNESW };
                hit.Children.Add(dot);
                grips[g] = hit;
                frame.Layer.Children.Add(hit);
                Hook(hit, g);
            }
            frame.FitChanged += PlaceBox;
            View = TwoColumns(frame, side, 236);
            Update();
        }

        void Hook(FrameworkElement e, Grip g)
        {
            e.MouseLeftButtonDown += (_, a) =>
            {
                if (m.HeadBox is not { } b) return;
                start = b; dragging = g; startPoint = a.GetPosition(frame.Layer);
                e.CaptureMouse();
                a.Handled = true;
            };
            e.MouseMove += (_, a) =>
            {
                if (start is not { } s || !e.IsMouseCaptured) return;
                var p = a.GetPosition(frame.Layer);
                m.SetHeadBox(Moved(s, dragging, (p.X - startPoint.X) / frame.Fit.Width, (p.Y - startPoint.Y) / frame.Fit.Height), final: false);
            };
            e.MouseLeftButtonUp += (_, a) =>
            {
                if (start is not { } s) return;
                var p = a.GetPosition(frame.Layer);
                start = null;
                e.ReleaseMouseCapture();
                m.SetHeadBox(Moved(s, dragging, (p.X - startPoint.X) / frame.Fit.Width, (p.Y - startPoint.Y) / frame.Fit.Height), final: true);
            };
        }

        /// 按住某个把手拖了 (dx, dy)（归一化）之后框变成什么样（和 Mac 一样）
        static Rect Moved(Rect r, Grip g, double dx, double dy)
        {
            double mn = CreateModel.MinHeadSide;
            switch (g)
            {
                case Grip.Move: return new Rect(r.X + dx, r.Y + dy, r.Width, r.Height);
                case Grip.TL: { double x = Math.Min(r.Left + dx, r.Right - mn), y = Math.Min(r.Top + dy, r.Bottom - mn); return new Rect(x, y, r.Right - x, r.Bottom - y); }
                case Grip.TR: { double y = Math.Min(r.Top + dy, r.Bottom - mn); return new Rect(r.X, y, Math.Max(mn, r.Width + dx), r.Bottom - y); }
                case Grip.BL: { double x = Math.Min(r.Left + dx, r.Right - mn); return new Rect(x, r.Y, r.Right - x, Math.Max(mn, r.Height + dy)); }
                default: return new Rect(r.X, r.Y, Math.Max(mn, r.Width + dx), Math.Max(mn, r.Height + dy));
            }
        }

        void PlaceBox()
        {
            var fit = frame.Fit;
            bool show = m.HeadBox is not null && !fit.IsEmpty;
            foreach (var e in grips.Values.Append(box).Append(label).Append<FrameworkElement>(shade)) e.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!show) return;
            var b = m.HeadBox!.Value;
            var r = new Rect(fit.X + b.X * fit.Width, fit.Y + b.Y * fit.Height, b.Width * fit.Width, b.Height * fit.Height);
            // 框外压暗
            shade.Data = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(fit), new RectangleGeometry(r, 6, 6));
            Canvas.SetLeft(box, r.X); Canvas.SetTop(box, r.Y); box.Width = r.Width; box.Height = r.Height;
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(label, r.X + 6);
            Canvas.SetTop(label, r.Y - 22 < fit.Y ? r.Y + 6 : r.Y - 22);
            foreach (var (g, e) in grips)
            {
                var c = g switch { Grip.TL => r.TopLeft, Grip.TR => r.TopRight, Grip.BL => r.BottomLeft, _ => r.BottomRight };
                Canvas.SetLeft(e, c.X - 13); Canvas.SetTop(e, c.Y - 13);
            }
        }

        public void Update()
        {
            frame.Set(m.Editor?.ImageSize ?? new Size(3, 4), m.PreviewImage, m.Editor == null);
            PlaceBox();
            if (start == null) BuildSide(); else UpdatePreview();
        }

        Image? previewImage;
        void UpdatePreview() { if (previewImage != null) previewImage.Source = m.HeadPortrait; }

        void BuildSide()
        {
            side.Children.Clear();
            if (!m.HasFace)
            {
                var t = new StackPanel { Orientation = Orientation.Horizontal };
                var ic = UI.Icon("face.dashed", 14, DP.Ink);
                ic.Margin = new Thickness(0, 0, 6, 0);
                t.Children.Add(ic);
                t.Children.Add(UI.Label(Text.One("create.head.noFace"), DP.Headline, DP.Ink));
                side.Children.Add(t);
                var row = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
                var tg = UI.Toggle(Text.One("create.head.useBox"), m.HeadBoxIsCustom, on => m.UseHeadBox(on));
                DockPanel.SetDock(tg, Dock.Right);
                row.Children.Add(tg);
                row.Children.Add(UI.Label(Text.One("create.head.useBox"), DP.Callout, DP.Ink, wrap: true, maxLines: 2));
                side.Children.Add(row);
                var d = UI.Label(Text.One(m.HeadBoxIsCustom ? "create.head.useBox.on" : "create.head.useBox.off"), DP.Callout, DP.Ink2, wrap: true, maxLines: 6);
                d.Margin = new Thickness(0, 8, 0, 0);
                side.Children.Add(d);
            }
            else side.Children.Add(UI.Label(Text.One("create.head.boxHint"), DP.Callout, DP.Ink2, wrap: true, maxLines: 6));
            var pt = UI.Label(Text.One("create.head.preview"), DP.Caption, DP.Ink3);
            pt.Margin = new Thickness(0, DP.Space.L, 0, 8);
            side.Children.Add(pt);
            // 全身照在 W2 画法做好后换上；现在给看裁出来的头
            var stage = PortraitStage(m.HeadPortrait, m.Rendering, 250, out previewImage, m.HeadStyle);
            side.Children.Add(stage);
            if (m.HasFace && m.HeadBoxIsCustom)
            {
                var reset = UI.Button(Text.One("create.head.resetBox"), ButtonKind.Ghost, ButtonSize.Small, m.ResetHeadBox, "arrow.counterclockwise");
                reset.HorizontalAlignment = HorizontalAlignment.Left;
                reset.Margin = new Thickness(-8, DP.Space.L, 0, 0);
                side.Children.Add(reset);
            }
        }
    }

    /// 小舞台（Mac PortraitStage）：这套造型的小景（高对比度时是纯纸面）+ 地上的影子
    static FrameworkElement PortraitStage(ImageSource? image, bool busy, double height, out Image? img, PetStyle? style = null)
    {
        var g = new Grid { Height = height };
        g.Children.Add(new Border { CornerRadius = new CornerRadius(DP.Radius.L), Background = DP.B(DP.Surface), BorderBrush = DP.B(DP.Hairline), BorderThickness = new Thickness(0.5) });
        var scenery = Sticker.Scenery(style ?? PetStyle.Hoodie);
        g.Children.Add(scenery);
        g.SizeChanged += (_, e) => scenery.Clip = new RectangleGeometry(new Rect(0.5, 0.5, Math.Max(0, e.NewSize.Width - 1), Math.Max(0, e.NewSize.Height - 1)), DP.Radius.L, DP.Radius.L);
        g.Children.Add(new Ellipse
        {
            Width = 110, Height = 13, Fill = DP.B(DP.Ink.Opacity(0.10)), VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 20), Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 8 },
        });
        img = new Image { Source = image, Stretch = Stretch.Uniform, Margin = new Thickness(28, 22, 28, 30), VerticalAlignment = VerticalAlignment.Bottom };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        g.Children.Add(img);
        if (busy && image == null) g.Children.Add(Spinner(18));
        return g;
    }

    // MARK: 名字和性格

    // MARK: 造型（Mac OutfitStep）

    sealed class OutfitView : IStepView
    {
        readonly CreateModel m;
        readonly Grid grid = new() { MaxWidth = 716, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Top };
        readonly TextBlock noFace;
        double stageHeight = 150;
        readonly Dictionary<PetStyle, Action<ImageSource?, bool, bool, double>> refresh = [];
        public FrameworkElement View { get; }

        public OutfitView(CreateModel m)
        {
            this.m = m;
            for (int i = 0; i < 3; i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < 2; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            noFace = UI.Label(Text.One("create.outfit.noFace"), DP.Callout, DP.Ink2, wrap: true, maxLines: 3);
            noFace.TextAlignment = TextAlignment.Center;
            noFace.Margin = new Thickness(0, DP.Space.M, 0, 0);
            noFace.MaxWidth = 560;
            noFace.HorizontalAlignment = HorizontalAlignment.Center;
            // 提示放在最下面，卡片区占剩下的地方（Mac：VStack 里 GeometryReader + 提示）
            var dock = new DockPanel { Margin = new Thickness(0, DP.Space.S, 0, 0) };
            DockPanel.SetDock(noFace, Dock.Bottom);
            dock.Children.Add(noFace);
            var host = new Grid();
            host.Children.Add(grid);
            dock.Children.Add(host);
            // 两行卡片要放得下：窗口矮的时候全身照跟着变矮（和 Mac 一样，文字那一截大约 94 点）
            host.SizeChanged += (_, e) =>
            {
                double h = Math.Min(168, Math.Max(68, (e.NewSize.Height - DP.Space.M) / 2 - 94));
                if (Math.Abs(h - stageHeight) > 1) { stageHeight = h; Update(); }
            };
            View = dock;
            Update();
        }

        public void Update()
        {
            int i = 0;
            foreach (var (id, _) in BodyCatalog.All)
            {
                if (refresh.TryGetValue(id, out var update))
                {
                    update(m.Portraits.GetValueOrDefault(id), m.Rendering, m.Style == id, stageHeight);
                    i++;
                    continue;
                }
                var card = StyleCard(id, stageHeight, () => m.Style = id, out var bind);
                refresh[id] = bind;
                bind(m.Portraits.GetValueOrDefault(id), m.Rendering, m.Style == id, stageHeight);
                card.Margin = new Thickness(i % 3 == 0 ? 0 : DP.Space.M / 2, i / 3 == 0 ? 0 : DP.Space.M / 2, i % 3 == 2 ? 0 : DP.Space.M / 2, i / 3 == 1 ? 0 : DP.Space.M / 2);
                Grid.SetColumn(card, i % 3);
                Grid.SetRow(card, i / 3);
                grid.Children.Add(card);
                i++;
            }
            // 没找到脸、也没自己框头：用头的造型会把整个人当成头（纸片人不用头，不提示）
            noFace.Visibility = !m.HasFace && !m.HeadBoxIsCustom && m.Style != PetStyle.Paper ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    /// 一种造型的选择卡（Mac StyleCard）：这套造型的小景 + 全身照，下面名字和一句话；选中的蓝边 + 右上角打勾
    static Button StyleCard(PetStyle style, double stageHeight, Action click, out Action<ImageSource?, bool, bool, double> bind)
    {
        var stage = new Grid { Height = stageHeight, ClipToBounds = true };
        stage.Clip = new RectangleGeometry(new Rect(0, 0, 4000, stageHeight), DP.Radius.M, DP.Radius.M);
        stage.SizeChanged += (_, e) => stage.Clip = new RectangleGeometry(new Rect(0, 0, e.NewSize.Width, e.NewSize.Height), DP.Radius.M, DP.Radius.M);
        stage.Children.Add(Sticker.Scenery(style));
        stage.Children.Add(new Ellipse
        {
            Width = 74, Height = 10, Fill = DP.B(DP.Ink.Opacity(0.10)), VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 9), Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 6 },
        });
        var pic = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(8, 8, 8, 12), VerticalAlignment = VerticalAlignment.Bottom };
        RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality);
        stage.Children.Add(pic);
        var spinner = Spinner(18);
        stage.Children.Add(spinner);
        bool selected = false;
        string name = BodyCatalog.Name(style), blurb = BodyCatalog.Blurb(style);
        var sp = new StackPanel();
        sp.Children.Add(stage);
        var title = UI.Label(name, DP.Name, selected ? DP.AccentText : DP.Ink);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        title.Margin = new Thickness(0, DP.Space.M, 0, 0);
        sp.Children.Add(title);
        var d = UI.Label(blurb, DP.Caption, DP.Ink2, wrap: true, maxLines: 2);
        d.TextAlignment = TextAlignment.Center;
        d.HorizontalAlignment = HorizontalAlignment.Center;
        d.Margin = new Thickness(0, 3, 0, 2);
        sp.Children.Add(d);

        var g = new Grid();
        var bd = new Border
        {
            Child = sp, Padding = new Thickness(DP.Space.S), CornerRadius = new CornerRadius(DP.Radius.L), Background = DP.B(DP.Surface),
            BorderBrush = DP.B(selected ? DP.Accent : DP.Hairline), BorderThickness = new Thickness(selected ? 2 : 0.5),
        };
        g.Children.Add(bd);
        var tick = new Grid { Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 10, 10, 0) };
        tick.Children.Add(new Ellipse { Fill = DP.B(DP.Accent) });
        var ck = UI.Icon("checkmark", 10, DP.OnAccent);
        ck.HorizontalAlignment = HorizontalAlignment.Center;
        ck.VerticalAlignment = VerticalAlignment.Center;
        tick.Children.Add(ck);
        g.Children.Add(tick);
        var b = new Button { Content = g, Template = Plain(), Cursor = Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        b.Click += (_, _) => click();
        void BorderState()
        {
            bd.BorderBrush = DP.B(selected ? DP.Accent : b.IsMouseOver ? DP.Ink3 : DP.Hairline);
            bd.BorderThickness = new Thickness(selected ? 2 : b.IsMouseOver ? 1 : 0.5);
        }
        b.MouseEnter += (_, _) => BorderState();
        b.MouseLeave += (_, _) => BorderState();
        AutomationProperties.SetName(b, name);
        bind = (image, busy, chosen, height) =>
        {
            selected = chosen;
            stage.Height = height;
            pic.Source = image;
            spinner.Visibility = busy && image == null ? Visibility.Visible : Visibility.Collapsed;
            tick.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
            title.Foreground = DP.B(selected ? DP.AccentText : DP.Ink);
            AutomationProperties.SetItemStatus(b, selected ? Text.One("win.ui.selected") : "");
            BorderState();
        };
        return b;
    }

    sealed class IdentityView : IStepView
    {
        readonly CreateModel m;
        readonly TextBlock bubbleText;
        readonly UniformGrid cards = new() { Columns = 2 };
        readonly TextBox name;
        readonly Image? portrait;
        public FrameworkElement View { get; }

        public IdentityView(CreateModel m)
        {
            this.m = m;
            var left = new StackPanel { Width = 250, VerticalAlignment = VerticalAlignment.Top };
            bubbleText = UI.Label(m.Personality.Sample(), Fonts.Body(13, FontWeights.Medium), DP.Ink, wrap: true, maxLines: 3);
            bubbleText.TextAlignment = TextAlignment.Center;
            var bubble = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            bubble.Children.Add(new Border
            {
                Child = bubbleText, Padding = new Thickness(14, 9, 14, 9), CornerRadius = new CornerRadius(14), Background = DP.B(DP.Raised),
                BorderBrush = DP.B(DP.Hairline), BorderThickness = new Thickness(0.5),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { Opacity = DP.Dark ? 0.3 : 0.08, BlurRadius = 8, ShadowDepth = 2, Direction = 270 },
            });
            bubble.Children.Add(new Path { Data = Geometry.Parse("M0,0 L14,0 L7,8 Z"), Fill = DP.B(DP.Raised), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, -0.5, 0, 0) });
            left.Children.Add(bubble);
            // 有全身照就给看穿着选好的造型的全身（Mac IdentityStep），还没画好就先看头
            var full = m.Portraits.TryGetValue(m.Style, out var pic) ? pic : null;
            var stage = PortraitStage(full ?? m.HeadImage, false, 300, out portrait, m.Style);
            stage.Margin = new Thickness(0, 6, 0, 0);
            left.Children.Add(stage);

            var right = new StackPanel { Margin = new Thickness(DP.Space.XL, 40, 0, 0) };
            right.Children.Add(UI.Label(Text.One("create.identity.name"), DP.Caption, DP.Ink3));
            name = new TextBox
            {
                Text = m.Name, FontFamily = Fonts.Title(20, FontWeights.SemiBold).Family, FontSize = 20, FontWeight = FontWeights.SemiBold,
                Foreground = DP.B(DP.Ink), CaretBrush = DP.B(DP.Ink), Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                MaxLength = PetsModel.MaxNameLength * 2, Padding = new Thickness(0), VerticalContentAlignment = VerticalAlignment.Center,
            };
            AutomationProperties.SetName(name, Text.One("create.identity.name"));
            var hint = UI.Label(Text.One("create.identity.name.placeholder"), DP.Callout, DP.Ink3);
            hint.IsHitTestVisible = false;
            hint.VerticalAlignment = VerticalAlignment.Center;
            hint.Visibility = name.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            AutomationProperties.SetHelpText(name, hint.Text);
            name.TextChanged += (_, _) => hint.Visibility = name.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            var nameBox = new Border
            {
                Child = new Grid { Children = { hint, name } }, Padding = new Thickness(12, 8, 12, 8), CornerRadius = new CornerRadius(DP.Radius.M), Background = DP.B(DP.Raised),
                BorderBrush = DP.B(DP.Hairline), BorderThickness = new Thickness(0.5), Width = 340, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0),
            };
            name.GotKeyboardFocus += (_, _) => { nameBox.BorderBrush = DP.B(DP.Accent); nameBox.BorderThickness = new Thickness(1.5); };
            name.LostKeyboardFocus += (_, _) => { nameBox.BorderBrush = DP.B(DP.Hairline); nameBox.BorderThickness = new Thickness(0.5); };
            name.TextChanged += (_, _) => { m.Name = name.Text; Footer?.Invoke(); };
            right.Children.Add(nameBox);
            var pl = UI.Label(Text.One("create.identity.personality"), DP.Caption, DP.Ink3);
            pl.Margin = new Thickness(0, DP.Space.L, 0, 8);
            right.Children.Add(pl);
            right.Children.Add(cards);
            var g = new Grid { MaxWidth = 860, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, DP.Space.S, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.Children.Add(left);
            Grid.SetColumn(right, 1);
            g.Children.Add(right);
            View = g;
            Update();
            // 一进来就能打字
            name.Loaded += (_, _) => { name.Focus(); name.SelectAll(); };
        }

        /// 名字改了：只要刷新页脚（「完成」能不能按）
        public Action? Footer;

        public void Update()
        {
            if (portrait != null) portrait.Source = m.Portraits.GetValueOrDefault(m.Style) ?? m.HeadImage;
            bubbleText.Text = m.Personality.Sample();
            cards.Children.Clear();
            foreach (var p in Enum.GetValues<PetPersonality>())
            {
                var c = PersonalityCard(p, p == m.Personality, () => { m.Personality = p; Update(); });
                c.Margin = new Thickness(0, 0, 10, 10);
                cards.Children.Add(c);
            }
        }
    }

    /// 一种性格的选择卡：彩色小图标 + 名字 + 一句话（新手介绍也用）
    public static Button PersonalityCard(PetPersonality p, bool selected, Action click)
    {
        var tint = p.Tint();
        var dock = new DockPanel();
        var ic = UI.Icon(p.Symbol(), 13, tint);
        var circle = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = DP.B(tint.Opacity(0.16)), Child = ic, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 10, 0) };
        DockPanel.SetDock(circle, Dock.Left);
        dock.Children.Add(circle);
        var t = new StackPanel();
        t.Children.Add(UI.Label(p.Title(), DP.Headline, selected ? DP.AccentText : DP.Ink));
        var d = UI.Label(p.Blurb(), DP.Caption, DP.Ink2, wrap: true, maxLines: 2);
        d.Margin = new Thickness(0, 2, 0, 0);
        t.Children.Add(d);
        dock.Children.Add(t);
        var bd = new Border
        {
            Child = dock, Padding = new Thickness(10), MinHeight = 62, CornerRadius = new CornerRadius(DP.Radius.M),
            Background = DP.B(selected ? DP.AccentSoft : DP.Surface), BorderBrush = DP.B(selected ? DP.Accent : DP.Hairline), BorderThickness = new Thickness(selected ? 1.5 : 0.5),
        };
        var b = new Button { Content = bd, Template = Plain(), Cursor = Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        b.Click += (_, _) => click();
        if (!selected)
        {
            b.MouseEnter += (_, _) => { bd.BorderBrush = DP.B(DP.Ink3.Opacity(0.6)); bd.BorderThickness = new Thickness(1); };
            b.MouseLeave += (_, _) => { bd.BorderBrush = DP.B(DP.Hairline); bd.BorderThickness = new Thickness(0.5); };
        }
        AutomationProperties.SetName(b, Text.One("create.personality.a11y", ("性格", p.Title()), ("说明", p.Blurb())));
        if (selected) AutomationProperties.SetItemStatus(b, Text.One("win.ui.selected"));
        return b;
    }

    static ControlTemplate Plain()
    {
        var t = new ControlTemplate(typeof(Button));
        t.VisualTree = new FrameworkElementFactory(typeof(ContentPresenter));
        return t;
    }
}

/// 照片缩略图：按 EXIF 方向转正（WPF 自己不转）
public static class PhotoThumb
{
    public static BitmapSource? Load(string path, int maxSide)
    {
        try
        {
            var dec = BitmapDecoder.Create(new Uri(path), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            var f = dec.Frames[0];
            int w = f.PixelWidth, h = f.PixelHeight;
            double k = Math.Min(1, (double)maxSide / Math.Max(w, h));
            BitmapSource b = k < 1 ? new TransformedBitmap(f, new ScaleTransform(k, k)) : f;
            ushort orient = 1;
            try { if (f.Metadata is BitmapMetadata md && md.GetQuery("System.Photo.Orientation") is ushort o) orient = o; } catch { }
            Transform? t = orient switch
            {
                2 => new ScaleTransform(-1, 1),
                3 => new RotateTransform(180),
                4 => new ScaleTransform(1, -1),
                5 => new TransformGroup { Children = { new ScaleTransform(-1, 1), new RotateTransform(270) } },
                6 => new RotateTransform(90),
                7 => new TransformGroup { Children = { new ScaleTransform(-1, 1), new RotateTransform(90) } },
                8 => new RotateTransform(270),
                _ => null,
            };
            if (t != null) b = new TransformedBitmap(b, t);
            b.Freeze();
            return b;
        }
        catch { return null; }
    }
}

/// 拖照片进来：文件就直接用；图片数据（比如从浏览器拖的）先存成临时文件
public static class PhotoDrop
{
    /// 读得了的照片（Windows 上读不了 HEIC，所以不收）
    public static readonly string[] Exts = [".jpg", ".jpeg", ".png", ".webp", ".bmp", ".gif"];

    public static bool Accepts(IDataObject d) =>
        d.GetDataPresent(DataFormats.FileDrop) && d.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } f && IsImage(f[0])
        || d.GetDataPresent(DataFormats.Bitmap);

    public static bool IsImage(string path) => Exts.Contains(System.IO.Path.GetExtension(path).ToLowerInvariant());

    public static string? Receive(IDataObject d)
    {
        if (d.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files && IsImage(files[0])) return files[0];
        if (d.GetData(DataFormats.Bitmap) is BitmapSource bmp)
        {
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"Tufty-drop-{Guid.NewGuid()}.png");
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var f = System.IO.File.Create(path);
            enc.Save(f);
            return path;
        }
        return null;
    }
}
