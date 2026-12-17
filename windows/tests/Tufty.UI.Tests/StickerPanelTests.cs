using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Tufty.Core;
using Tufty.UI;
using Xunit;

namespace Tufty.UI.Tests;

/// 「奶油贴纸 + 轻玻璃」托盘面板（V07 / V08）：和 Mac 校准版对齐的排版、顺序、禁用和余量头像
public class StickerPanelTests
{
    static PetInfo P(string name, PetStatus s = PetStatus.OnDesk, double hunger = 70) => new(Guid.NewGuid(), name, null, hunger, 40, s);

    static PanelModel M(IReadOnlyList<PetInfo> pets, int sel = 0, bool concealed = false, List<PetAction>? log = null)
    {
        var m = new PanelModel { CanFollow = true, HideKeys = ["Ctrl", "Alt", "P"] };
        if (log != null) m.Perform = log.Add;
        m.Update(pets, concealed);
        m.Select(pets[sel].Id);
        return m;
    }

    static IEnumerable<DependencyObject> All(DependencyObject root)
    {
        yield return root;
        foreach (var c in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var d in All(c)) yield return d;
    }

    static FrameworkElement Lay(FrameworkElement v, double width)
    {
        v.Measure(new Size(width, double.PositiveInfinity));
        v.Arrange(new Rect(v.DesiredSize));
        v.UpdateLayout();
        return v;
    }

    /// 四个操作块（按顺序）
    static List<Button> Tiles(FrameworkElement v) =>
        All(v).OfType<UniformGrid>().First().Children.OfType<Button>().ToList();

    [Fact]
    public void EveryCaseFitsAt352And300InEveryLanguage() => Sta.Run(() =>
    {
        foreach (var lang in Text.All)
        {
            Text.Use(lang);
            foreach (var (title, m) in StickerPanelSheet.Cases(null, null))
                foreach (var w in new[] { StickerPanelView.Width, 300.0 })
                {
                    var v = Lay(StickerPanelView.Build(m, width: w), w);
                    Assert.Equal(w, v.ActualWidth);
                    Assert.InRange(v.ActualHeight, 250, 760);
                    // 每个操作块的字都没被截断（放不下就换两列、再放不下就换行）
                    foreach (var tb in All(v).OfType<UniformGrid>().SelectMany(g => All(g).OfType<TextBlock>()))
                    {
                        var full = new TextBlock { Text = tb.Text, FontFamily = tb.FontFamily, FontSize = tb.FontSize, FontWeight = tb.FontWeight };
                        full.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                        Assert.True(full.DesiredSize.Width <= tb.ActualWidth * 2 + 0.5, $"{lang} {title} {w}：「{tb.Text}」放不下");
                    }
                }
        }
        Text.Use("zh-Hans");
    });

    [Fact]
    public void RebuiltActionsKeepIdentityAndExposeStateInAllLanguages() => Sta.Run(() =>
    {
        try
        {
            foreach (var lang in Text.All)
            {
                Text.Use(lang);
                var pet = P("A");
                FrameworkElement View(PetStatus status) => StickerPanelView.Build(M([pet with { Status = status }]));
                var awake = Tiles(View(PetStatus.OnDesk));
                var sleeping = View(PetStatus.Sleeping);
                var following = View(PetStatus.Following);
                Assert.Equal(4, awake.Count);
                Assert.Null(StickerPanelView.FocusTarget(StickerPanelView.Build(M([P("A")])), awake[2]));
                for (int i = 0; i < awake.Count; i++)
                {
                    var next = Tiles(sleeping)[i];
                    Assert.Same(next, StickerPanelView.FocusTarget(sleeping, awake[i]));
                    var peer = new ButtonAutomationPeer(next);
                    Assert.True(next.IsTabStop && next.Focusable);
                    Assert.NotNull(next.FocusVisualStyle);
                    Assert.IsAssignableFrom<IInvokeProvider>(peer.GetPattern(PatternInterface.Invoke));
                    Assert.False(string.IsNullOrWhiteSpace(peer.GetName()));
                    if (i < 2) continue;
                    var disabled = new ButtonAutomationPeer(Tiles(following)[i]);
                    Assert.False(disabled.IsEnabled());
                    Assert.False(string.IsNullOrWhiteSpace(disabled.GetHelpText()));
                    Assert.Null(StickerPanelView.FocusTarget(following, awake[i]));
                }
                Assert.Equal(Text.One("panel.action.wake"), new ButtonAutomationPeer(Tiles(sleeping)[2]).GetName());
            }
        }
        finally { Text.Use("zh-Hans"); }
    });

    [Fact]
    public void ManagerTracksSameNamedPetsAndExposesToggleState() => Sta.Run(() =>
    {
        var m = M([P("A"), P("A")]);
        m.BeginSelection();
        var old = All(StickerPanelView.Build(m)).OfType<CheckBox>().Last();
        m.Check(m.Pets[1].Id, false);
        var rebuilt = StickerPanelView.Build(m);
        var target = Assert.IsType<CheckBox>(StickerPanelView.FocusTarget(rebuilt, old));
        Assert.Same(All(rebuilt).OfType<CheckBox>().Last(), target);
        var peer = new CheckBoxAutomationPeer(target);
        var toggle = Assert.IsAssignableFrom<IToggleProvider>(peer.GetPattern(PatternInterface.Toggle));
        Assert.Equal(ToggleState.Off, toggle.ToggleState);
        Assert.Contains(Text.One("panel.manage.willStore"), peer.GetName());
        m.CancelSelection();
        Assert.Null(StickerPanelView.FocusTarget(StickerPanelView.Build(m), target));
    });

    [Fact]
    public void HighContrastUsesSystemFocusAndDisablesMotion() => Sta.Run(() =>
    {
        var style = Tufty.UI.UI.FocusRing(new CornerRadius(4), highContrast: true);
        var template = Assert.IsType<ControlTemplate>(Assert.Single(style.Setters.OfType<Setter>()).Value);
        var host = new Control { Template = template };
        host.ApplyTemplate();
        var ring = Assert.IsType<Border>(VisualTreeHelper.GetChild(host, 0));
        Assert.Equal(SystemColors.HighlightColor, Assert.IsType<SolidColorBrush>(ring.BorderBrush).Color);
        Assert.True(ButtonFeedback.CanAnimate(true, true, false));
        Assert.False(ButtonFeedback.CanAnimate(true, false, false));
        Assert.False(ButtonFeedback.CanAnimate(true, true, true));
        Assert.False(ButtonFeedback.CanAnimate(false, true, false));
    });

    [Fact]
    public void ManagementScrollAndAccessibleTargets() => Sta.Run(() =>
    {
        foreach (var lang in Text.All)
        {
            Text.Use(lang);
            var m = M(Enumerable.Range(0, 7).Select(_ => P("TuftyLongName")).ToArray());
            var panel = Lay(StickerPanelView.Build(m), 352);
            Assert.NotNull(Tiles(panel)[3].ContextMenu);
            Assert.Contains(All(panel).OfType<Button>(), b => AutomationProperties.GetName(b) == Text.One("panel.recall.help"));
            m.BeginSelection();
            m.CheckAll(false);
            var v = Lay(StickerPanelView.Build(m, width:300), 300);
            var scroll = Assert.Single(All(v).OfType<ScrollViewer>());
            Assert.True(scroll.ScrollableHeight > 0);
            Assert.InRange(scroll.ActualHeight, 249, 251);
            var checks = All(v).OfType<CheckBox>().ToArray();
            Assert.Equal(7, checks.Length);
            Assert.All(checks, b =>
            {
                Assert.False(b.IsChecked);
                Assert.True(b.Focusable);
                Assert.Contains("TuftyLongName", AutomationProperties.GetName(b));
            });
            var arrows = All(v).OfType<Button>().Where(b => AutomationProperties.GetName(b).Contains("TuftyLongName")).ToArray();
            Assert.Equal(7, arrows.Length);
            Assert.All(arrows, b => Assert.False(b.IsEnabled));
        }
        Text.Use("zh-Hans");
    });

    [Fact]
    public void ActionsFollowTheApprovedOrder() => Sta.Run(() =>
    {
        Text.Use("zh-Hans");
        var log = new List<PetAction>();
        var a = P("小诗");
        var v = Lay(StickerPanelView.Build(M([a], log: log)), StickerPanelView.Width);
        var tiles = Tiles(v);
        Assert.Equal(["投喂", "聊天", "哄睡", "找到它"], tiles.Select(AutomationProperties.GetName).ToArray());
        foreach (var t in tiles) t.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal<PetAction>([new PetAction.Feed(a.Id), new PetAction.Chat(a.Id), new PetAction.ToggleSleep(a.Id), new PetAction.Recall(a.Id)], log);
        // 中文一排四个
        Assert.Equal(4, All(v).OfType<UniformGrid>().First().Columns);
        // 睡着：第三个变成叫醒
        var sleeping = Lay(StickerPanelView.Build(M([P("小诗", PetStatus.Sleeping)])), StickerPanelView.Width);
        Assert.Equal("叫醒", AutomationProperties.GetName(Tiles(sleeping)[2]));
    });

    [Fact]
    public void FollowingAndConcealedDisableTheRightTiles() => Sta.Run(() =>
    {
        Text.Use("zh-Hans");
        var following = Tiles(Lay(StickerPanelView.Build(M([P("小诗", PetStatus.Following), P("阿柒")])), StickerPanelView.Width));
        Assert.Equal([true, true, false, false], following.Select(t => t.IsEnabled).ToArray());
        Assert.False(string.IsNullOrEmpty(following[3].ToolTip as string));     // 灰掉的说明原因
        var hidden = Tiles(Lay(StickerPanelView.Build(M([P("小诗", PetStatus.Hidden)], concealed: true)), StickerPanelView.Width));
        Assert.All(hidden, t => Assert.False(t.IsEnabled));
        Assert.All(hidden, t => Assert.Equal(Text.One("panel.action.concealed.help"), t.ToolTip));
    });

    [Fact]
    public void ColumnsFallBackToTwoWhenNarrow() => Sta.Run(() =>
    {
        string[] longest = ["Feed", "Chat", "Nap", "Find a very long name"];
        Assert.Equal(2, StickerPanelView.ColumnCount(longest, 312));
        Assert.Equal(4, StickerPanelView.ColumnCount(["投喂", "聊天", "哄睡", "找到它"], 312));
    });

    [Fact]
    public void FiveOrMorePetsShowThreeAvatarsAndTheRest()
    {
        var four = Enumerable.Range(0, 4).Select(i => P($"p{i}")).ToList();
        var m4 = M(four);
        Assert.Equal(4, m4.VisiblePets.Count);
        Assert.Empty(m4.MorePets);

        var six = Enumerable.Range(0, 6).Select(i => P($"p{i}")).ToList();
        var m6 = M(six, sel: 5);
        Assert.Equal(3, m6.VisiblePets.Count);
        Assert.Contains(m6.VisiblePets, p => p.Id == six[5].Id);          // 选中的那只一定看得到
        Assert.Equal(3, m6.MorePets.Count);
        Assert.Equal(6, m6.VisiblePets.Concat(m6.MorePets).Select(p => p.Id).Distinct().Count());
    }

    [Fact]
    public void PositionSplitsTheScreenInThree()
    {
        Text.Use("zh-Hans");
        Assert.Equal("在主屏左侧", PanelModel.Position(0.1, true, false));
        Assert.Equal("在副屏中间", PanelModel.Position(0.5, false, false));
        Assert.Equal("在主屏右侧散步", PanelModel.Position(0.9, true, true));
    }

    [Fact]
    public void AvatarMenuHoldsReplaceAndPutAway() => Sta.Run(() =>
    {
        Text.Use("zh-Hans");
        var dango = P("小团子") with { IsDefault = true };
        var a = P("小诗");
        var m = M([dango, a]);
        m.HasCreate = true;
        string[] Items(PetInfo p) => PanelView.AvatarMenu(m, p).Items.OfType<MenuItem>().Select(i => i.Header as string ?? "").ToArray();
        Assert.Contains(Text.One("panel.action.replace"), Items(dango));
        Assert.Contains(Text.One("panel.menu.putAway"), Items(a));
    });
}
