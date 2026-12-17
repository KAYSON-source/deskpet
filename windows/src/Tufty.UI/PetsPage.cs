using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Tufty.Core;

namespace Tufty.UI;

/// 「我的桌宠」（和 Mac 版 DPPetsPage 一样）：卡片墙，点一张进详情。每次内容变了整块重搭
/// （正在改名时先不重搭，改完再搭，免得把输入框冲掉）。
/// 详情左边 Mac 有全身照、造型、装扮：全身的画法在 W2，这里先放大头像；造型、装扮等画法好了再加
public sealed class PetsPage
{
    readonly PetsModel m;
    readonly Border root = new();
    /// 窗口里的东西：内容 + 浮在上面的分享 / 导入卡片、底部提示、拖进来时的提示
    readonly Grid host = new();
    readonly Grid overlays = new();
    bool editing;
    /// 卡片上正在填的（重搭时留着）：分享的是哪只、导入的是哪个
    ShareState shareState = new();
    Guid? shareFor, importFor;
    System.Windows.Threading.DispatcherTimer? noticeTimer;
    Guid? noticeFor;

    public PetsPage(PetsModel model)
    {
        m = model;
        host.Children.Add(root);
        host.Children.Add(overlays);
        m.Changed += Rebuild;
        Rebuild();
    }

    /// 放进窗口里的东西
    public FrameworkElement View => host;

    /// 正在改名（自测用）
    public bool IsEditing => editing;

    /// 详情里的人设编辑框：同一只一直用同一个（整页重搭时搬过去），离开这只时存一下
    PersonaEditor? persona;
    public PersonaEditor? Persona => persona;

    /// 存下人设里还没存的（关窗口、离开详情时）
    public void CommitPersona() => persona?.Commit();

    public void Rebuild()
    {
        var opened = m.Opened;
        if (persona != null && (opened == null || opened.Id != persona.PetId || opened.IsDefault))
        {
            persona.Commit();
            persona = null;
        }
        // 正在人设里输入：不重搭（每秒的刷新会把输入框冲掉），和改名一样
        bool typing = persona?.IsTyping == true;
        if (typing && opened != null) persona!.Update(opened);
        if (!editing && !typing)              // 改完名 StopEditing 会再搭一次
        {
            root.Background = Sticker.Paper();
            var body = m.Opened is { } p ? Detail(p) : Wall();
            root.Child = UI.Scroll(body);
        }
        Overlays();
    }

    /// 分享 / 导入卡片、底部提示、拖进来的提示
    void Overlays()
    {
        overlays.Children.Clear();
        if (m.CanUndo && m.Share == null && m.Importing == null && m.Notice == null)
        {
            var undo = StickerPanelView.UndoBar(m.Perform);
            undo.VerticalAlignment = VerticalAlignment.Bottom;
            undo.HorizontalAlignment = HorizontalAlignment.Center;
            undo.Margin = new Thickness(16);
            overlays.Children.Add(undo);
        }
        if (m.Dropping) overlays.Children.Add(ShareCards.DropHint());
        bool focusNote = false;
        if (m.Importing is { } d)
        {
            if (importFor != d.Id) { importFor = d.Id; shareState = new ShareState(); }
            overlays.Children.Add(ShareCards.Import(m, d, shareState));
        }
        else if (m.Share is { } sd)
        {
            if (shareFor != sd.PetID) { shareFor = sd.PetID; shareState = new ShareState { WithPersona = sd.CanShareVoice }; focusNote = true; }
            var pet = m.Pets.FirstOrDefault(x => x.Id == sd.PetID);
            overlays.Children.Add(ShareCards.Share(m, sd, pet?.Head, shareState));
            if (focusNote && shareState.Focus is { } box) box.Loaded += (_, _) => box.Focus();
        }
        if (m.Importing == null) importFor = null;
        if (m.Share == null) shareFor = null;
        if (m.Notice is { } n)
        {
            overlays.Children.Add(ShareCards.NoticeBar(m, n));
            if (noticeFor != n.Id)
            {
                // 几秒后自己消失（出错的留久一点）
                noticeFor = n.Id;
                noticeTimer?.Stop();
                noticeTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(n.IsError ? 8 : 6) };
                noticeTimer.Tick += (_, _) => { noticeTimer?.Stop(); if (m.Notice?.Id == n.Id) m.SetNotice(null); };
                noticeTimer.Start();
            }
        }
    }

    /// 有卡片开着（Esc 先关卡片）
    public bool CloseCard()
    {
        if (m.Importing != null) { m.CancelImport(); return true; }
        if (m.Share != null) { m.CancelShare(); return true; }
        return false;
    }

    // MARK: 卡片墙

    FrameworkElement Wall()
    {
        var sp = new StackPanel { Margin = new Thickness(28, 24, 28, 28) };
        // 标题、几只、右边导入 / 新建
        var head = new DockPanel();
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom };
        if (m.HasImport)
        {
            var imp = UI.Button(Text.One("pets.grid.import"), ButtonKind.Secondary, click: () => m.Perform(new PetAction.ImportPack()), symbol: "tray.and.arrow.down");
            imp.ToolTip = Text.One("pets.grid.import.help");
            right.Children.Add(imp);
        }
        if (m.HasCreate)
        {
            var add = UI.Button(Text.One("pets.grid.new"), ButtonKind.Primary, click: () => m.Perform(new PetAction.NewPet()), symbol: "plus");
            add.Margin = new Thickness(8, 0, 0, 0);
            right.Children.Add(add);
        }
        DockPanel.SetDock(right, Dock.Right);
        head.Children.Add(right);
        // 贴纸风标题（Mac StickerTitle）：爪印方块 + 标题 + 几只
        var titles = Sticker.Title("pawprint", Text.One("pets.grid.title"), PetsModel.Summary(m.Pets, m.Concealed));
        right.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(titles);
        sp.Children.Add(head);

        var bar = ShowHideBar();
        bar.Margin = new Thickness(0, DP.Space.L + 4, 0, 0);
        sp.Children.Add(bar);

        var cards = new AdaptiveGrid { MinColumn = 200, MaxColumn = 280, Gap = DP.Space.L, Margin = new Thickness(0, DP.Space.L + 4, 0, 0) };
        foreach (var p in m.Pets) cards.Children.Add(Card(p));
        if (m.HasCreate) cards.Children.Add(NewCard());
        sp.Children.Add(cards);
        return sp;
    }

    /// 「全部桌宠 显示 | 隐藏」：一直在这里（隐藏了才冒出个「显示」按钮的话，平时就找不到隐藏在哪）
    FrameworkElement ShowHideBar()
    {
        var dock = new DockPanel();
        var sw = UI.ShowHideSwitch(m.Concealed, m.HideKeys, () => m.Perform(new PetAction.ToggleConcealed()));
        sw.VerticalAlignment = VerticalAlignment.Center;
        sw.Margin = new Thickness(10, 0, 0, 0);
        DockPanel.SetDock(sw, Dock.Right);
        dock.Children.Add(sw);
        var ic = UI.Icon(m.Concealed ? "eye.slash" : "eye", 18, StickerPanelView.Pal.Key);
        ic.Margin = new Thickness(0, 0, 10, 0);
        ic.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(ic, Dock.Left);
        dock.Children.Add(ic);
        var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        t.Children.Add(UI.Label(Text.One(m.Concealed ? "pets.showHide.title.hidden" : "pets.showHide.title.shown"), DP.Headline, DP.Ink));
        var d = UI.Label(Text.One(m.Concealed ? "pets.showHide.detail.hidden" : "pets.showHide.detail.shown"), DP.Caption, DP.Ink3, wrap: true, maxLines: 2);
        d.Margin = new Thickness(0, 2, 0, 0);
        t.Children.Add(d);
        dock.Children.Add(t);
        // 浮在纸面上的一条贴纸玻璃（Mac .dpGlass(cornerRadius: 18, sticker: true)）
        var glass = UI.GlassPanel(dock, DP.Space.M, translucent: true);
        glass.CornerRadius = new CornerRadius(18);
        return glass;
    }

    /// 卡片墙里的一张（Mac DPPetCard）：这套造型的小景 + 全身照、等级、名字、心情、两条属性；点卡片进详情。
    /// 全身照由 App 缓存：饱食、心情变了不重画，换图、造型、装扮才换
    FrameworkElement Card(PetInfo p)
    {
        bool stored = p.Status == PetStatus.Stored;
        var sp = new StackPanel();
        var style = new PetStyle(p.Style);
        var stage = new Grid { Height = 116, ClipToBounds = true };
        stage.Clip = new RectangleGeometry(new Rect(0, 0, 4000, 116), 14, 14);
        stage.SizeChanged += (_, e) => stage.Clip = new RectangleGeometry(new Rect(0, 0, e.NewSize.Width, e.NewSize.Height), 14, 14);
        stage.Children.Add(Sticker.Scenery(style));
        FrameworkElement pic;
        if (m.Portrait(p.Id, style) is { } full)
        {
            var img = new Image { Source = stored ? Sticker.Faded(full) : full, Stretch = Stretch.Uniform, Margin = new Thickness(0, 8, 0, 8) };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            img.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 6, ShadowDepth = 3, Direction = 270, Opacity = 0.08, Color = Colors.Black };
            pic = img;
        }
        else pic = UI.Avatar(stored ? Gray(p.Head) : p.Head, 66, p.Status);
        if (stored) pic.Opacity = 0.84;
        pic.HorizontalAlignment = HorizontalAlignment.Center;
        pic.VerticalAlignment = VerticalAlignment.Center;
        stage.Children.Add(pic);
        var lv = UI.Chip($"Lv {p.Level}", "star.fill", ChipTone.Accent);
        lv.HorizontalAlignment = HorizontalAlignment.Right;
        lv.VerticalAlignment = VerticalAlignment.Top;
        lv.Margin = new Thickness(8);
        lv.ToolTip = Text.One("pets.card.level.help", ("等级", p.BondTitle));
        AutomationProperties.SetName(lv, Text.One("pets.card.level.a11y", ("级数", $"{p.Level}"), ("等级", p.BondTitle)));
        stage.Children.Add(lv);
        sp.Children.Add(stage);

        var nameRow = new DockPanel { Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        if (p.Status != PetStatus.OnDesk)
        {
            var chip = UI.StatusChip(p.Status);
            chip.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(chip, Dock.Right);
            nameRow.Children.Add(chip);
        }
        var nameLabel = UI.Label(p.Name, DP.Name, StickerPanelView.Pal.Ink);
        nameLabel.TextTrimming = TextTrimming.CharacterEllipsis;
        nameLabel.ToolTip = p.Name;
        nameRow.Children.Add(nameLabel);
        sp.Children.Add(nameRow);
        var mood = UI.Label(p.MoodLine, DP.Callout, StickerPanelView.Pal.Muted);
        mood.TextTrimming = TextTrimming.CharacterEllipsis;
        mood.Margin = new Thickness(0, 2, 0, 0);
        sp.Children.Add(mood);
        var h = UI.StatBar(Stat.Hunger, p.Hunger, compact: true);
        h.Margin = new Thickness(0, 10, 0, 0);
        sp.Children.Add(h);
        var a = UI.StatBar(Stat.Affection, p.Affection, compact: true);
        a.Margin = new Thickness(0, 10, 0, 0);
        sp.Children.Add(a);

        var row = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        var detail = UI.Button(Text.One("pets.card.detail"), ButtonKind.Ghost, ButtonSize.Small, () => m.Open(p.Id), "chevron.right", symbolAfter: true);
        detail.Margin = new Thickness(0, 0, -8, 0);         // 文字按钮的底只在鼠标移上去时出现：字和卡片右边对齐
        DockPanel.SetDock(detail, Dock.Right);
        row.Children.Add(detail);
        if (PrimaryButton(p) is { } b) { b.HorizontalAlignment = HorizontalAlignment.Left; row.Children.Add(b); }
        else row.Children.Add(new Border());
        sp.Children.Add(row);

        var card = new Border
        {
            Child = sp,
            Padding = new Thickness(DP.Space.M + 2),
            CornerRadius = new CornerRadius(DP.Radius.L),
            Background = DP.B(DP.Surface),
            BorderBrush = DP.B(DP.Hairline),
            BorderThickness = new Thickness(0.5),
            Effect = UI.CardShadow(1),
            Cursor = Cursors.Hand,
        };
        // 鼠标移上去：强调色细边（和 Mac 一样）
        card.MouseEnter += (_, _) => { card.BorderBrush = DP.B(DP.Accent.Opacity(0.45)); card.BorderThickness = new Thickness(1); };
        card.MouseLeave += (_, _) => { card.BorderBrush = DP.B(DP.Hairline); card.BorderThickness = new Thickness(0.5); };
        // 点卡片空白处进详情（读屏、键盘用卡片里的「详情」按钮）
        card.MouseLeftButtonUp += (_, e) => { if (e.OriginalSource is not DependencyObject d || FindButton(d) == null) m.Open(p.Id); };
        card.ContextMenu = Menu(p, showDetail: true);
        AutomationProperties.SetName(card, Text.One("pets.card.a11y", ("名字", p.Name), ("心情", p.MoodLine)));
        return card;
    }

    static Button? FindButton(DependencyObject d)
    {
        for (var x = d; x != null; x = VisualTreeHelper.GetParent(x) ?? LogicalTreeHelper.GetParent(x))
        {
            if (x is Button b) return b;
            if (x is Border { Cursor: { } c } && c == Cursors.Hand) return null;
        }
        return null;
    }

    Button? PrimaryButton(PetInfo p)
    {
        if (p.IsDefault)
        {
            if (!m.HasCreate) return null;
            var r = UI.Button(Text.One("pets.card.replace"), ButtonKind.Secondary, ButtonSize.Small, () => m.Perform(new PetAction.NewPet()));
            r.ToolTip = Text.One("pets.card.replace.help");
            return r;
        }
        if (p.Status == PetStatus.Stored)
            return UI.Button(Text.One("pets.card.putOnDesk"), ButtonKind.Secondary, ButtonSize.Small, () => m.Perform(new PetAction.PutOnDesk(p.Id)));
        bool can = PanelModel.CanPutAway(p, m.Pets);
        var b = UI.Button(Text.One("pets.card.putAway"), ButtonKind.Secondary, ButtonSize.Small, () => m.Perform(new PetAction.PutAway(p.Id)));
        b.IsEnabled = can;
        b.ToolTip = Text.One(can ? "pets.card.putAway.help" : "pets.card.putAway.lastOne");
        ToolTipService.SetShowOnDisabled(b, true);
        return b;
    }

    /// 卡片墙最后一张：新建一只（虚线框）
    FrameworkElement NewCard()
    {
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        var plus = new Border
        {
            Width = 44, Height = 44, CornerRadius = new CornerRadius(22), Background = DP.B(DP.AccentSoft),
            Child = UI.Icon("plus", 18, DP.AccentText), HorizontalAlignment = HorizontalAlignment.Center,
        };
        sp.Children.Add(plus);
        var t = UI.Label(Text.One("pets.newCard.title"), DP.Headline, DP.Ink);
        t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 10, 0, 0);
        sp.Children.Add(t);
        var d = UI.Label(Text.One("pets.newCard.detail"), DP.Caption, DP.Ink3, wrap: true, maxLines: 2);
        d.HorizontalAlignment = HorizontalAlignment.Center; d.TextAlignment = TextAlignment.Center; d.Margin = new Thickness(12, 10, 12, 0);
        sp.Children.Add(d);
        var dash = new System.Windows.Shapes.Rectangle
        {
            RadiusX = DP.Radius.L, RadiusY = DP.Radius.L, StrokeThickness = 1.2, StrokeDashArray = [5 / 1.2, 4 / 1.2],
            Stroke = DP.B(DP.Ink3.Opacity(0.45)), Fill = DP.B(DP.Ink.Opacity(0.025)),
        };
        var g = new Grid { MinHeight = 208, Cursor = Cursors.Hand, Background = Brushes.Transparent };
        g.Children.Add(dash);
        g.Children.Add(sp);
        g.MouseEnter += (_, _) => { dash.Stroke = DP.B(DP.Accent.Opacity(0.6)); dash.Fill = DP.B(DP.Ink.Opacity(0.05)); };
        g.MouseLeave += (_, _) => { dash.Stroke = DP.B(DP.Ink3.Opacity(0.45)); dash.Fill = DP.B(DP.Ink.Opacity(0.025)); };
        var btn = new Button { Content = g, Template = Plain(), Focusable = true };
        btn.Click += (_, _) => m.Perform(new PetAction.NewPet());
        AutomationProperties.SetName(btn, Text.One("pets.newCard.title"));
        return btn;
    }

    /// 右键一只（卡片、详情页的全身照）的菜单：和 Mac DPPetMenuItems 一样
    ContextMenu Menu(PetInfo p, bool showDetail)
    {
        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem { Header = p.Name, IsEnabled = false });
        MenuItem Item(string text, Action a, bool enabled = true)
        {
            var i = new MenuItem { Header = text, IsEnabled = enabled };
            i.Click += (_, _) => a();
            return i;
        }
        if (showDetail) menu.Items.Add(Item(Text.One("pets.menu.detail"), () => m.Open(p.Id)));
        if (p.Status == PetStatus.Stored) menu.Items.Add(Item(Text.One("pets.menu.putOnDesk"), () => m.Perform(new PetAction.PutOnDesk(p.Id))));
        else if (!p.IsDefault) menu.Items.Add(Item(Text.One("pets.menu.putAway"), () => m.Perform(new PetAction.PutAway(p.Id)), PanelModel.CanPutAway(p, m.Pets)));
        menu.Items.Add(new Separator());
        menu.Items.Add(PetMenus.Style(p, m.Perform));
        if (!p.IsDefault)
        {
            menu.Items.Add(PetMenus.Outfit(p, m.Perform));
            menu.Items.Add(new Separator());
            menu.Items.Add(Item(Text.One("pets.menu.share"), () => m.Perform(new PetAction.Share(p.Id))));
            menu.Items.Add(new Separator());
            menu.Items.Add(Item(Text.One("pets.menu.delete", ("名字", p.Name)), () => m.Perform(new PetAction.Delete(p.Id))));
        }
        return menu;
    }

    // MARK: 详情

    FrameworkElement Detail(PetInfo p)
    {
        var sp = new StackPanel { Margin = new Thickness(28, 20, 28, 28) };
        var back = UI.Button(Text.One("pets.detail.back"), ButtonKind.Ghost, ButtonSize.Small, () => m.Open(null), "chevron.left");
        back.HorizontalAlignment = HorizontalAlignment.Left;
        back.Margin = new Thickness(-8, 0, 0, 0);
        sp.Children.Add(back);

        var cols = new Grid { Margin = new Thickness(0, DP.Space.L, 0, 0) };
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(236) });
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(DP.Space.XL) });
        cols.ColumnDefinitions.Add(new ColumnDefinition());
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        left.Children.Add(Stage(p));
        var styles = Styles(p);
        styles.Margin = new Thickness(0, DP.Space.L, 0, 0);
        left.Children.Add(styles);
        if (!p.IsDefault)
        {
            var dress = DressUp(p);
            dress.Margin = new Thickness(0, DP.Space.L, 0, 0);
            left.Children.Add(dress);
        }
        cols.Children.Add(left);

        var right = new StackPanel();
        void Add(UIElement e, double gap = DP.Space.L + 2)
        {
            if (right.Children.Count > 0 && e is FrameworkElement fe) fe.Margin = new Thickness(fe.Margin.Left, gap, fe.Margin.Right, fe.Margin.Bottom);
            right.Children.Add(e);
        }
        Add(Identity(p));
        Add(BondBlock(p));
        Add(Actions(p));
        if (!p.IsDefault && m.Pets.Count > 1)
        {
            var only = UI.Button(Text.One("panel.visibility.only"), ButtonKind.Secondary, ButtonSize.Small,
                () => m.Perform(new PetAction.ShowOnly(p.Id)));
            only.IsEnabled = m.Concealed || p.Status == PetStatus.Stored || PanelModel.OnDesk(m.Pets) > 1;
            only.HorizontalAlignment = HorizontalAlignment.Left;
            Add(only);
        }
        Add(Record(p));
        if (!p.IsDefault)
        {
            if (persona?.PetId != p.Id)
                persona = new PersonaEditor(p, x => m.Perform(new PetAction.SetPersona(p.Id, x)), () => m.Perform(new PetAction.TryPersona(p.Id)));
            else persona.Update(p);
            if (persona.View.Parent is Panel old) old.Children.Remove(persona.View);
            Add(persona.View);
        }
        Add(Footer(p));
        System.Windows.Controls.Grid.SetColumn(right, 2);
        cols.Children.Add(right);
        sp.Children.Add(cols);
        return sp;
    }

    /// 左边：站在地上的全身照（还没渲染出来时用大头像）
    FrameworkElement Stage(PetInfo p)
    {
        bool stored = p.Status == PetStatus.Stored;
        var g = new Grid { Height = 272 };
        g.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(DP.Radius.L),
            Background = DP.B(DP.Surface),
            BorderBrush = DP.B(DP.Hairline),
            BorderThickness = new Thickness(0.5),
        });
        var scenery = Sticker.Scenery(new PetStyle(p.Style));
        g.Children.Add(scenery);
        g.SizeChanged += (_, e) => scenery.Clip = new RectangleGeometry(
            new Rect(0.5, 0.5, Math.Max(0, e.NewSize.Width - 1), Math.Max(0, e.NewSize.Height - 1)), DP.Radius.L, DP.Radius.L);
        // 地上的影子
        g.Children.Add(new System.Windows.Shapes.Ellipse
        {
            Width = 120, Height = 14, Fill = DP.B(DP.Ink.Opacity(0.10)), VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 22), Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 8 },
        });
        if (m.Portrait(p.Id, new PetStyle(p.Style)) is { } full)
        {
            // 全身照：站在影子上（和 Mac 一样最大 200×220）
            var img = new Image
            {
                Source = stored ? Gray(full) : full, Stretch = Stretch.Uniform, MaxWidth = 200, MaxHeight = 220,
                VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 24),
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            AutomationProperties.SetName(img, p.Name);
            if (stored) img.Opacity = 0.8;
            g.Children.Add(img);
        }
        else
        {
            var av = UI.Avatar(stored ? Gray(p.Head) : p.Head, 120);
            av.VerticalAlignment = VerticalAlignment.Bottom;
            av.Margin = new Thickness(0, 0, 0, 56);
            if (stored) av.Opacity = 0.8;
            g.Children.Add(av);
        }
        if (p.Status != PetStatus.OnDesk)
        {
            var chip = UI.StatusChip(p.Status);
            chip.HorizontalAlignment = HorizontalAlignment.Left;
            chip.VerticalAlignment = VerticalAlignment.Top;
            chip.Margin = new Thickness(10);
            g.Children.Add(chip);
        }
        g.ContextMenu = Menu(p, showDetail: false);
        g.Background = Brushes.Transparent;
        return g;
    }

    /// 造型：6 格小全身照，现在的打勾；能重新修图的下面有「重新修图」（和 Mac outfits 一样）
    FrameworkElement Styles(PetInfo p)
    {
        var sp = new StackPanel();
        sp.Children.Add(UI.Label(Text.One("pets.detail.style"), DP.Caption, DP.Ink3));
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(-4, 4, -4, 0) };
        var current = BodyCatalog.Known(new PetStyle(p.Style));
        foreach (var (id, name) in BodyCatalog.All)
        {
            bool on = id == current;
            var cell = new Grid();
            var col = new StackPanel();
            FrameworkElement pic = m.Portrait(p.Id, id) is { } src
                ? new Image { Source = src, Stretch = Stretch.Uniform, Height = 62 }
                : new Border { Height = 62, Child = UI.Icon("person.fill", 28, DP.Ink3) };
            if (pic is Image im) RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
            col.Children.Add(pic);
            var label = UI.Label(name, Fonts.Body(11, on ? FontWeights.SemiBold : FontWeights.Medium), on ? DP.AccentText : DP.Ink2);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.Margin = new Thickness(0, 6, 0, 0);
            col.Children.Add(label);
            cell.Children.Add(col);
            if (on)
            {
                var tick = UI.Icon("checkmark.circle.fill", 15, DP.Accent);
                tick.HorizontalAlignment = HorizontalAlignment.Right;
                tick.VerticalAlignment = VerticalAlignment.Top;
                tick.Margin = new Thickness(0, -2, -2, 0);
                cell.Children.Add(tick);
            }
            var tile = UI.SelectTile(cell, on, DP.Radius.M, new Thickness(4, 8, 4, 8), name, 2);
            tile.Margin = new Thickness(4);
            tile.Click += (_, _) => m.Perform(new PetAction.SetStyle(p.Id, id));
            grid.Children.Add(tile);
        }
        sp.Children.Add(grid);
        if (p.CanEditCutout)
        {
            var edit = UI.Button(Text.One("pets.detail.editCutout"), ButtonKind.Ghost, ButtonSize.Small, () => m.Perform(new PetAction.EditCutout(p.Id)), "scissors");
            edit.HorizontalAlignment = HorizontalAlignment.Left;
            edit.Margin = new Thickness(-8, DP.Space.XS, 0, 0);
            edit.ToolTip = Text.One("pets.detail.editCutout.help");
            sp.Children.Add(edit);
        }
        return sp;
    }

    /// 装扮：帽子 / 眼镜 / 脖子上的，每样一排小按钮，第一个是「不戴」（和 Mac dressUp 一样）
    FrameworkElement DressUp(PetInfo p)
    {
        var o = p.Outfit;
        var sp = new StackPanel();
        sp.Children.Add(UI.Label(Text.One("pets.detail.dressUp"), DP.Caption, DP.Ink3));
        void Set(Outfit n) => m.Perform(new PetAction.SetOutfit(p.Id, n));
        sp.Children.Add(DressRow(Text.One("pets.detail.dressUp.hat"), Enum.GetValues<HatKind>(), o.Hat, k => k.Name(), null,
            k => Set(new Outfit(k, o.Glasses, o.Neck))));
        sp.Children.Add(DressRow(Text.One("pets.detail.dressUp.glasses"), Enum.GetValues<GlassesKind>(), o.Glasses, k => k.Name(),
            p.CanWearGlasses ? null : Text.One("pets.detail.dressUp.glasses.noEyes"), k => Set(new Outfit(o.Hat, k, o.Neck))));
        sp.Children.Add(DressRow(Text.One("pets.detail.dressUp.neck"), Enum.GetValues<NeckKind>(), o.Neck, k => k.Name(), null,
            k => Set(new Outfit(o.Hat, o.Glasses, k))));
        return sp;
    }

    static FrameworkElement DressRow<T>(string title, T[] all, T? current, Func<T, string> name, string? disabledHint, Action<T?> pick)
        where T : struct, Enum
    {
        var sp = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        AutomationProperties.SetName(sp, title);
        sp.Children.Add(UI.Label(title, Fonts.Body(11, FontWeights.Medium), DP.Ink2));
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(-3, 2, -3, 0) };
        void Chip(string text, bool on, Action a)
        {
            var label = UI.Label(text, Fonts.Body(11, on ? FontWeights.SemiBold : FontWeights.Medium), on ? DP.AccentText : DP.Ink2);
            // 放不下就缩小一点（和 Mac minimumScaleFactor 一样），不截断
            var fit = new Viewbox { Child = label, StretchDirection = StretchDirection.DownOnly, Stretch = Stretch.Uniform, Height = label.FontSize * 1.4 };
            var chip = UI.SelectTile(fit, on, DP.Radius.S, new Thickness(4, 6, 4, 6), text, 1.5, tintSelected: true);
            chip.Margin = new Thickness(3);
            chip.ToolTip = text;
            chip.Click += (_, _) => a();
            grid.Children.Add(chip);
        }
        Chip(Text.One("pets.detail.dressUp.none"), current == null, () => pick(null));
        foreach (var k in all) Chip(name(k), current is { } c && c.Equals(k), () => pick(k));
        if (disabledHint != null) { grid.IsEnabled = false; grid.Opacity = 0.45; }
        sp.Children.Add(grid);
        if (disabledHint != null) sp.Children.Add(UI.Label(disabledHint, DP.Caption, DP.Ink3, wrap: true, maxLines: 2));
        return sp;
    }

    FrameworkElement Identity(PetInfo p)
    {
        var sp = new StackPanel();
        var row = new DockPanel();
        if (editing && editingId == p.Id) row.Children.Add(NameEditor(p));
        else
        {
            var name = UI.Label(p.Name, DP.Display, DP.Ink);
            name.VerticalAlignment = VerticalAlignment.Center;
            if (!p.IsDefault)
            {
                var pen = UI.IconButton("pencil", Text.One("pets.detail.rename"), 26, () => StartEditing(p));
                pen.Margin = new Thickness(8, 0, 0, 0);
                pen.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(name, Dock.Left);
                DockPanel.SetDock(pen, Dock.Left);
                var share = UI.Button(Text.One("pets.detail.share"), ButtonKind.Secondary, ButtonSize.Small, () => m.Perform(new PetAction.Share(p.Id)), "square.and.arrow.up");
                share.ToolTip = Text.One("pets.detail.share.help");
                share.VerticalAlignment = VerticalAlignment.Center;
                share.Margin = new Thickness(8, 0, 0, 0);
                DockPanel.SetDock(share, Dock.Right);
                row.Children.Add(share);
                row.Children.Add(name);
                row.Children.Add(pen);
                name.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) StartEditing(p); };
                row.Children.Add(new Border());
            }
            else row.Children.Add(name);
        }
        sp.Children.Add(row);
        var mood = UI.Label(p.IsDefault ? Text.One("pets.detail.defaultMood") : p.MoodLine, DP.BodyText, DP.Ink2);
        mood.Margin = new Thickness(0, 4, 0, 0);
        sp.Children.Add(mood);
        return sp;
    }

    Guid? editingId;
    TextBox? nameBox;

    void StartEditing(PetInfo p)
    {
        if (p.IsDefault) return;
        editing = true;                                    // 改名时不重搭（定时刷新会把输入框冲掉）
        editingId = p.Id;
        root.Child = UI.Scroll(Detail(p));
        nameBox?.Dispatcher.BeginInvoke(() => { nameBox?.Focus(); nameBox?.SelectAll(); }, System.Windows.Threading.DispatcherPriority.Input);
    }

    FrameworkElement NameEditor(PetInfo p)
    {
        var box = new TextBox
        {
            Text = p.Name,
            MaxLength = PetsModel.MaxNameLength * 2,          // 按 char 算，emoji 占两个；真正截断在 CleanName
            FontFamily = DP.Display.Family, FontSize = DP.Display.Size, FontWeight = DP.Display.Weight,
            Foreground = DP.B(DP.Ink), Background = DP.B(DP.Raised), CaretBrush = DP.B(DP.Ink),
            BorderBrush = DP.B(DP.Accent), BorderThickness = new Thickness(1.5), Padding = new Thickness(6, 0, 6, 0),
            MinWidth = 160, MaxWidth = 320, VerticalContentAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(box, Text.One("pets.detail.name.placeholder"));
        nameBox = box;
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { Commit(); e.Handled = true; }
            else if (e.Key == Key.Escape) { CancelEditing(); e.Handled = true; }
        };
        box.LostKeyboardFocus += (_, _) => { if (editing) Commit(); };
        var ok = UI.Button(Text.One("pets.detail.name.ok"), ButtonKind.Primary, ButtonSize.Small, Commit);
        ok.Margin = new Thickness(8, 0, 0, 0);
        ok.VerticalAlignment = VerticalAlignment.Center;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(box);
        row.Children.Add(ok);
        return row;

        void Commit() => CommitName(box.Text, p);
    }

    /// 改名完成（回车、点「好」、点到别处）：整理过、和原来不一样才改
    public void CommitName(string text, PetInfo p)
    {
        if (!editing) return;
        StopEditing();
        if (PetsModel.CleanName(text) is { } n && n != p.Name) m.Perform(new PetAction.Rename(p.Id, n));
    }

    public void CancelEditing() { if (editing) StopEditing(); }

    void StopEditing()
    {
        editing = false;
        editingId = null;
        nameBox = null;
        Rebuild();
    }

    /// 自测用：进改名（不用点铅笔）
    public void BeginRename(Guid id) { if (m.Pets.FirstOrDefault(x => x.Id == id) is { } p) StartEditing(p); }

    FrameworkElement BondBlock(PetInfo p)
    {
        var sp = new StackPanel();
        var chips = new WrapPanel();
        void Chip(FrameworkElement c) { c.Margin = new Thickness(0, 0, 6, 4); chips.Children.Add(c); }
        Chip(UI.Chip($"Lv {p.Level} · {p.BondTitle}", "star.fill", ChipTone.Accent));
        if (p.DayCount() is { } d) Chip(UI.Chip(Text.One("pets.detail.dayCount", ("天数", $"{d}")), "calendar"));
        if (!p.IsDefault) Chip(PersonalityChip(p));
        sp.Children.Add(chips);
        var bars = new StackPanel { MaxWidth = 360, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) };
        bars.Children.Add(UI.StatBar(Stat.Hunger, p.Hunger));
        var a = UI.StatBar(Stat.Affection, p.Affection);
        a.Margin = new Thickness(0, 10, 0, 0);
        bars.Children.Add(a);
        bars.Width = 360;
        sp.Children.Add(bars);
        var hint = UI.Label(BondHint(p), DP.Caption, DP.Ink3, wrap: true, maxLines: 2);
        hint.Margin = new Thickness(0, 10, 0, 0);
        sp.Children.Add(hint);
        return sp;
    }

    public static string BondHint(PetInfo p) => Bond.ToNext(p.Affection) is not { } n
        ? Text.One("pets.detail.bond.max", ("等级", Bond.Title(Bond.MaxLevel)))
        : Text.One("pets.detail.bond.next", ("点数", $"{n}"), ("级数", $"{p.Level + 1}"), ("等级", Bond.Title(p.Level + 1)));

    /// 性格小标签，点开换性格
    FrameworkElement PersonalityChip(PetInfo p)
    {
        var tint = p.Personality.Tint();
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var ic = UI.Icon(p.Personality.Symbol(), 10, tint);
        ic.Margin = new Thickness(0, 0, 4, 0);
        row.Children.Add(ic);
        row.Children.Add(UI.Label(p.Personality.Title(), Fonts.Body(11, FontWeights.Medium), tint));
        var chev = UI.Icon("chevron.down", 7, tint);
        chev.Margin = new Thickness(4, 1, 0, 0);
        chev.Opacity = 0.7;
        row.Children.Add(chev);
        var pill = new Border { Child = row, Height = 20, Padding = new Thickness(8, 0, 8, 0), CornerRadius = new CornerRadius(10), Background = DP.B(tint.Opacity(0.13)) };
        var btn = new Button { Content = pill, Template = Plain(), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Top };
        btn.MouseEnter += (_, _) => pill.Background = DP.B(tint.Opacity(0.2));
        btn.MouseLeave += (_, _) => pill.Background = DP.B(tint.Opacity(0.13));
        var menu = new ContextMenu();
        foreach (var k in Enum.GetValues<PetPersonality>())
        {
            var i = new MenuItem { Header = k.Title(), IsCheckable = true, IsChecked = k == p.Personality };
            i.Click += (_, _) => { if (k != p.Personality) m.Perform(new PetAction.SetPersonality(p.Id, k)); };
            menu.Items.Add(i);
        }
        btn.ContextMenu = menu;
        btn.Click += (_, _) => { menu.PlacementTarget = btn; menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; menu.IsOpen = true; };
        btn.ToolTip = Text.One("pets.personality.help", ("说明", p.Personality.Blurb()));
        AutomationProperties.SetName(btn, Text.One("pets.personality.a11y", ("性格", p.Personality.Title())));
        return btn;
    }

    FrameworkElement Actions(PetInfo p)
    {
        if (PanelModel.BodyFor(p, m.Concealed) == PanelModel.Body.Stored)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var put = UI.Button(Text.One("pets.detail.putOnDesk"), ButtonKind.Primary, click: () => m.Perform(new PetAction.PutOnDesk(p.Id)), symbol: "arrow.down.to.line");
            row.Children.Add(put);
            var hint = UI.Label(Text.One("pets.detail.putOnDesk.hint"), DP.Caption, DP.Ink3, wrap: true, maxLines: 2);
            hint.Margin = new Thickness(10, 0, 0, 0);
            hint.VerticalAlignment = VerticalAlignment.Center;
            hint.MaxWidth = 240;
            row.Children.Add(hint);
            return row;
        }
        // 和托盘面板同一组按钮；全部隐藏时灰掉，旁边就是「显示 | 隐藏」
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left, Width = 360 };
        var grid = PanelView.ActionGrid(p, m.Pets, m.Concealed, m.Perform, m.HasCreate, m.Displays);
        sp.Children.Add(grid);
        if (p.Status == PetStatus.Following) sp.Children.Add(StickerPanelView.FollowHint());
        if (m.CanFollow)
        {
            var follow = PanelView.FollowRow(p, m.Pets.FirstOrDefault(x => x.Status == PetStatus.Following)?.Name, m.Concealed, m.Perform);
            follow.Margin = new Thickness(0, 10, 0, 0);
            sp.Children.Add(follow);
        }
        if (m.Concealed)
        {
            // 说明在左边（放不下折行），开关在右边；都在按钮那么宽里
            var r = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var sw = UI.ShowHideSwitch(true, m.HideKeys, () => m.Perform(new PetAction.ToggleConcealed()));
            sw.VerticalAlignment = VerticalAlignment.Center;
            sw.Margin = new Thickness(10, 0, 0, 0);
            DockPanel.SetDock(sw, Dock.Right);
            r.Children.Add(sw);
            var t = UI.Label(Text.One("pets.detail.concealedHint"), DP.Caption, DP.Ink3, wrap: true, maxLines: 3);
            t.VerticalAlignment = VerticalAlignment.Center;
            r.Children.Add(t);
            sp.Children.Add(r);
        }
        return sp;
    }

    FrameworkElement Record(PetInfo p)
    {
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left };
        sp.Children.Add(UI.Label(Text.One("pets.record.title"), DP.Caption, DP.Ink3));
        var g = new UniformGridRow();
        g.Children.Add(RecordItem($"{p.TimesPetted}", Text.One("pets.record.petted.unit"), Text.One("pets.record.petted")));
        g.Children.Add(RecordItem($"{p.FoodsEaten}", Text.One("pets.record.foods.unit"), Text.One("pets.record.foods")));
        g.Children.Add(RecordItem($"{p.FilesEaten}", Text.One("pets.record.files.unit"), Text.One("pets.record.files")));
        g.Children.Add(RecordItem(p.CreatedAt is { } c ? DateText(c) : "—", "", Text.One("pets.record.arrived")));
        sp.Children.Add(new Border
        {
            Child = g,
            Width = 420,
            Margin = new Thickness(0, 8, 0, 0),
            Padding = new Thickness(0, DP.Space.M, 0, DP.Space.M),
            CornerRadius = new CornerRadius(DP.Radius.M),
            Background = DP.B(DP.Surface),
            BorderBrush = DP.B(DP.Hairline),
            BorderThickness = new Thickness(0.5),
        });
        return sp;
    }

    /// 来的日子：今年的不写年份；不是今年的写成 2025.3.4（一格放不下「2025年3月4日」）
    public static string DateText(DateTime utc, DateTime? now = null)
    {
        var d = utc.ToLocalTime();
        bool thisYear = d.Year == (now ?? DateTime.Now).Year;
        var fmt = Text.One(thisYear ? "pets.record.arrived.dateFormat.thisYear" : "pets.record.arrived.dateFormat.otherYear");
        // Mac 的日期格式和 .NET 的写法一样（M、d、yyyy、MMM、引号里的字原样）；单独一个字母的要加 % 才不被当成标准格式
        if (fmt.Length == 1) fmt = "%" + fmt;
        return d.ToString(fmt, CultureInfo.GetCultureInfo(Text.Language));
    }

    static FrameworkElement RecordItem(string value, string unit, string label)
    {
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var top = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        var v = UI.Label(value, Fonts.Title(17, FontWeights.SemiBold), DP.Ink);
        System.Windows.Documents.Typography.SetNumeralAlignment(v, FontNumeralAlignment.Tabular);
        top.Children.Add(v);
        if (unit.Length > 0)
        {
            var u = UI.Label(unit, DP.Caption, DP.Ink3);
            u.Margin = new Thickness(2, 0, 0, 2);
            u.VerticalAlignment = VerticalAlignment.Bottom;
            top.Children.Add(u);
        }
        // 放不下时整体缩小一点（Mac 的 minimumScaleFactor 0.7）
        sp.Children.Add(new Viewbox { Child = top, StretchDirection = StretchDirection.DownOnly, MaxWidth = 100, Height = 24 });
        var l = UI.Label(label, DP.Caption, DP.Ink3);
        l.HorizontalAlignment = HorizontalAlignment.Center;
        l.Margin = new Thickness(0, 3, 0, 0);
        sp.Children.Add(l);
        return sp;
    }

    FrameworkElement Footer(PetInfo p)
    {
        if (p.IsDefault)
        {
            // 上面已经有「换成朋友」了，这里只说一句会发生什么
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = UI.Icon("info.circle", 11, DP.Ink3);
            ic.Margin = new Thickness(0, 0, 6, 0);
            row.Children.Add(ic);
            row.Children.Add(UI.Label(Text.One("pets.detail.defaultFooter"), DP.Caption, DP.Ink3, wrap: true, maxLines: 2));
            return row;
        }
        var del = UI.Button(Text.One("pets.detail.delete", ("名字", p.Name)), ButtonKind.Destructive, ButtonSize.Small, () => m.Perform(new PetAction.Delete(p.Id)), "trash");
        del.HorizontalAlignment = HorizontalAlignment.Left;
        del.Margin = new Thickness(-8, 0, 0, 0);
        del.ToolTip = Text.One("pets.detail.delete.help");
        return del;
    }

    // MARK: 小工具

    static ControlTemplate Plain()
    {
        var t = new ControlTemplate(typeof(Button));
        t.VisualTree = new FrameworkElementFactory(typeof(ContentPresenter));
        return t;
    }

    static ImageSource? Gray(ImageSource? s) => s is BitmapSource b ? PanelView.Grayscale(b) : s;
}

/// 卡片墙的格子（Mac 的 adaptive 列）：每列至少 MinColumn 宽，放得下几列放几列，列宽撑满但不超过 MaxColumn
public sealed class AdaptiveGrid : Panel
{
    public double MinColumn { get; set; } = 200;
    public double MaxColumn { get; set; } = 280;
    public double Gap { get; set; } = 16;

    (int Cols, double W) Layout(double width)
    {
        if (double.IsInfinity(width)) width = MaxColumn * 3 + Gap * 2;
        int cols = Math.Max(1, (int)((width + Gap) / (MinColumn + Gap)));
        double w = Math.Min(MaxColumn, (width - Gap * (cols - 1)) / cols);
        return (cols, w);
    }

    protected override Size MeasureOverride(Size available)
    {
        var (cols, w) = Layout(available.Width);
        double total = 0, rowH = 0;
        int i = 0;
        // 一行里的卡片一样高（取最高的）
        var heights = new List<double>();
        foreach (UIElement c in InternalChildren)
        {
            c.Measure(new Size(w, double.PositiveInfinity));
            rowH = Math.Max(rowH, c.DesiredSize.Height);
            if (++i % cols == 0) { heights.Add(rowH); rowH = 0; }
        }
        if (i % cols != 0) heights.Add(rowH);
        rows = heights;
        total = heights.Sum() + Gap * Math.Max(0, heights.Count - 1);
        return new Size(double.IsInfinity(available.Width) ? cols * w + Gap * (cols - 1) : available.Width, total);
    }

    List<double> rows = [];

    protected override Size ArrangeOverride(Size final)
    {
        var (cols, w) = Layout(final.Width);
        double y = 0;
        int i = 0;
        foreach (UIElement c in InternalChildren)
        {
            int r = i / cols, k = i % cols;
            double h = r < rows.Count ? rows[r] : c.DesiredSize.Height;
            if (k == 0 && r > 0) y += rows[r - 1] + Gap;
            c.Arrange(new Rect(k * (w + Gap), y, w, h));
            i++;
        }
        return final;
    }
}

/// 小档案那一行：几格一样宽
public sealed class UniformGridRow : System.Windows.Controls.Primitives.UniformGrid
{
    public UniformGridRow() { Rows = 1; }
}
