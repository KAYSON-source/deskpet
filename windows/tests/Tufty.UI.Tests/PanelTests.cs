using Tufty.Core;
using Tufty.UI;

namespace Tufty.UI.Tests;

/// Mac Tests/PetUITests/MenuPanelTests.swift 的移植（5 个同名），加上 PetsPageTests 里的 putAwayRules（面板的「收起」用它）
public class PanelTests
{
    static PetInfo Pet(string name, PetStatus s, bool isDefault = false) =>
        new(Guid.NewGuid(), name, null, 50, 10, s) { IsDefault = isDefault };

    /// 打开面板时默认选桌面上的第一只；刷新后继续选着同一只；选中的被删了就换回桌面上的第一只
    [Fact]
    public void PanelKeepsSelectionAcrossRefreshes()
    {
        PetInfo a = Pet("收起的", PetStatus.Stored), b = Pet("桌面上的", PetStatus.OnDesk), c = Pet("睡着的", PetStatus.Sleeping);
        var m = new PanelModel();
        m.Update([a, b, c], false);
        Assert.Equal(b.Id, m.SelectedId);                  // 不选收起来的那只

        m.Select(c.Id);
        m.Update([a, b, c], false);
        Assert.Equal(c.Id, m.SelectedId);

        m.Update([a, b], false);                           // c 被删掉了
        Assert.Equal(b.Id, m.SelectedId);

        m.Select(Guid.NewGuid());                          // 不存在的：不理
        Assert.Equal(b.Id, m.SelectedId);

        m.Update([], false);
        Assert.Null(m.SelectedId);
        Assert.Null(m.Selected);
    }

    /// 选中的这只下面显示什么：藏起来了 → 显示桌宠；收起来了 → 放到桌面上；在桌面上 → 四个按钮（睡着的显示「叫醒」）
    [Fact]
    public void PanelBodyDependsOnStatus()
    {
        Assert.Equal(PanelModel.Body.Actions, PanelModel.BodyFor(Pet("a", PetStatus.OnDesk), false));
        Assert.Equal(PanelModel.Body.Actions, PanelModel.BodyFor(Pet("a", PetStatus.Docked), false));
        Assert.Equal(PanelModel.Body.ActionsSleeping, PanelModel.BodyFor(Pet("a", PetStatus.Sleeping), false));
        Assert.Equal(PanelModel.Body.Stored, PanelModel.BodyFor(Pet("a", PetStatus.Stored), false));
        Assert.Equal(PanelModel.Body.Concealed, PanelModel.BodyFor(Pet("a", PetStatus.Hidden), true));
        // 藏着的时候选了一只收起来的：还是可以放到桌面上（会顺便把大家叫出来）
        Assert.Equal(PanelModel.Body.Stored, PanelModel.BodyFor(Pet("a", PetStatus.Stored), true));
        Assert.Equal(PanelModel.Body.Concealed, PanelModel.BodyFor(null, false));
    }

    /// 「全部隐藏」还是「隐藏」、能不能收起：看桌面上有几只（藏着的也算在桌面上）
    [Fact]
    public void PanelCountsPetsOnDesk()
    {
        var m = new PanelModel();
        m.Update([Pet("a", PetStatus.OnDesk), Pet("b", PetStatus.Docked), Pet("c", PetStatus.Stored)], false);
        Assert.Equal(2, m.OnDeskCount);
        m.Update([Pet("a", PetStatus.Hidden), Pet("b", PetStatus.Hidden), Pet("c", PetStatus.Stored)], true);
        Assert.Equal(2, m.OnDeskCount);
        Assert.Equal("a", m.Selected?.Name);
    }

    [Fact]
    public void StatusLabels()
    {
        Assert.True(PetStatus.Docked.IsOnDesk() && PetStatus.Sleeping.IsOnDesk());
        Assert.False(PetStatus.Stored.IsOnDesk() || PetStatus.Hidden.IsOnDesk());
        Assert.Equal("在屏幕边上偷看你", Pet("a", PetStatus.Docked).MoodLine);
        // Windows 的说法：躲在托盘里（Mac 是菜单栏）
        Assert.Equal("躲在托盘里", Pet("a", PetStatus.Hidden).MoodLine);
    }

    [Fact]
    public void PanelKnowsTheFollower()
    {
        var m = new PanelModel();
        m.Update([Pet("a", PetStatus.OnDesk), Pet("b", PetStatus.Stored)], false);
        Assert.Null(m.FollowerName);
        m.Update([Pet("a", PetStatus.OnDesk), Pet("跟班", PetStatus.Following), Pet("b", PetStatus.Stored)], false);
        Assert.Equal("跟班", m.FollowerName);
        Assert.Equal(2, m.OnDeskCount);                    // 当跟班的也算在桌面上
        Assert.Equal(PanelModel.Body.Actions, PanelModel.BodyFor(Pet("跟班", PetStatus.Following), false));
        Assert.True(PetStatus.Following.IsOnDesk());
        Assert.Equal("跟着你的鼠标跑", Pet("跟班", PetStatus.Following).MoodLine);
    }

    /// Mac PetsPageTests.putAwayRules
    [Fact]
    public void PutAwayRules()
    {
        PetInfo a = Pet("a", PetStatus.OnDesk), b = Pet("b", PetStatus.Docked), s = Pet("s", PetStatus.Stored), d = Pet("团子", PetStatus.OnDesk, isDefault: true);
        Assert.True(PanelModel.CanPutAway(a, [a, b, s]));
        Assert.False(PanelModel.CanPutAway(a, [a, s]));
        Assert.False(PanelModel.CanPutAway(s, [a, b, s]));
        Assert.False(PanelModel.CanPutAway(d, [d, a]));
        PetInfo h1 = Pet("h1", PetStatus.Hidden), h2 = Pet("h2", PetStatus.Hidden);
        Assert.True(PanelModel.CanPutAway(h1, [h1, h2]));
    }

    /// 内容变了才通知面板重搭（选同一只不算）
    [Fact]
    public void ChangedFiresOnRealChanges()
    {
        var m = new PanelModel();
        int n = 0;
        m.Changed += () => n++;
        PetInfo a = Pet("a", PetStatus.OnDesk), b = Pet("b", PetStatus.OnDesk);
        m.Update([a, b], false);
        m.Select(a.Id);
        m.Select(Guid.NewGuid());
        Assert.Equal(1, n);
        m.Select(b.Id);
        Assert.Equal(2, n);
        // 每半秒填一次同样的内容：不通知；数字变了、藏起来了才通知
        m.Update([a, b], false);
        Assert.Equal(2, n);
        m.Update([a, b with { Hunger = 49 }], false);
        Assert.Equal(3, n);
        m.Update([a, b with { Hunger = 49 }], true);
        Assert.Equal(4, n);
        // 一开始一只都没有：也要通知一次（面板要画「还没有桌宠」）
        var e = new PanelModel(); int k = 0; e.Changed += () => k++;
        e.Update([], false);
        Assert.Equal(1, k);
    }
}

/// 面板画出来：每种语言、每种情况都是 300 宽；「全部桌宠」的说明一行放得下（不被截断）；按钮全部隐藏时不能点
public class PanelViewTests
{
    [Fact]
    public void PanelRendersEveryCase() => Sta.Run(() =>
    {
        foreach (var lang in Text.All)
        {
            Text.Use(lang);
            foreach (var (title, m) in PanelSheet.Cases(null))
            {
                var v = PanelView.Build(m);
                v.Measure(new System.Windows.Size(PanelView.Width, double.PositiveInfinity));
                v.Arrange(new System.Windows.Rect(v.DesiredSize));
                v.UpdateLayout();
                Assert.Equal(PanelView.Width, v.ActualWidth);
                Assert.InRange(v.ActualHeight, 250, 520);
                var detail = Text.One(m.Concealed ? "panel.showHide.detail.hidden" : "panel.showHide.detail.shown");
                var tb = Find<System.Windows.Controls.TextBlock>(v).Single(t => t.Text == detail);
                var full = new System.Windows.Controls.TextBlock { Text = detail, FontFamily = tb.FontFamily, FontSize = tb.FontSize };
                full.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
                Assert.True(full.DesiredSize.Width <= tb.ActualWidth + 0.5, $"{lang} {title}：说明放不下（{full.DesiredSize.Width:0} > {tb.ActualWidth:0}）");
                var tiles = Find<System.Windows.Controls.Button>(v).Where(b => b.Content is System.Windows.Controls.DockPanel).ToList();
                if (PanelModel.BodyFor(m.Selected, m.Concealed) == PanelModel.Body.Concealed)
                    Assert.All(tiles, b => Assert.False(b.IsEnabled));
            }
        }
        Text.Use("zh-Hans");
    });

    internal static IEnumerable<T> Find<T>(System.Windows.DependencyObject root) where T : System.Windows.DependencyObject
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var c = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (c is T t) yield return t;
            foreach (var x in Find<T>(c)) yield return x;
        }
    }
}
