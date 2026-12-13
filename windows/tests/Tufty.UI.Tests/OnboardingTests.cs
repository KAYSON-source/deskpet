using System.Windows.Input;
using Tufty.Core;
using Tufty.UI;

namespace Tufty.UI.Tests;

/// Mac OnboardingTests 的移植：翻页夹在范围里、选照片 / 跳过交给 App；每页三种语言都搭得起来，没有 Mac 的说法
public class OnboardingTests
{
    [Fact]
    public void PagesStayInRangeAndHandOffToApp()
    {
        string? chosen = null; int skipped = 0, changes = 0;
        var m = new OnboardingModel { OnPhoto = p => chosen = p, OnSkip = () => skipped++ };
        m.Changed += () => changes++;
        Assert.True(m.IsFirst && !m.IsLast);
        m.Back();
        Assert.Equal(0, m.Page);
        Assert.Equal(0, changes);                  // 没翻动：不通知
        m.Next(); m.Next(); m.Next();
        Assert.True(m.IsLast && m.Page == 2);
        Assert.Equal(2, changes);
        m.Go(-3);
        Assert.Equal(0, m.Page);
        m.Choose("a.jpg"); m.Skip();
        Assert.Equal(("a.jpg", 1), (chosen, skipped));
    }

    [Fact]
    public void KeysTurnPagesAndEscSkips() => Sta.Run(() =>
    {
        int skipped = 0, picked = 0;
        var m = new OnboardingModel { OnSkip = () => skipped++, PickPhoto = () => picked++ };
        var page = new OnboardingPage(m);
        Assert.False(page.HandleKey(Key.Left));    // 第一页：← 不用
        page.HandleKey(Key.Right);
        page.HandleKey(Key.Enter);
        Assert.Equal(2, m.Page);
        Assert.False(page.HandleKey(Key.Right));   // 最后一页：→ 不用
        page.HandleKey(Key.Enter);                 // 最后一页回车 = 选照片
        page.HandleKey(Key.Escape);
        Assert.Equal((1, 1), (picked, skipped));
        Assert.False(page.HandleKey(Key.A));
    });

    [Fact]
    public void EveryPageBuildsWithWindowsWording() => Sta.Run(() =>
    {
        foreach (var lang in Text.All)
        {
            Text.Use(lang);
            foreach (var c in OnboardingSheet.Cases.Append("about"))
            {
                var v = c == "about" ? AboutPage.Build("1.0.0") : OnboardingSheet.Build(c, null);
                v.Measure(new System.Windows.Size(v.Width, double.PositiveInfinity));
                v.Arrange(new System.Windows.Rect(v.DesiredSize));
                v.UpdateLayout();
                var texts = PanelViewTests.Find<System.Windows.Controls.TextBlock>(v).Select(t => t.Text).ToList();
                Assert.NotEmpty(texts);
                Assert.DoesNotContain(texts, t => t.Contains("Mac") || t.Contains("菜单栏") || t.Contains("메뉴 막대") || t.Contains("menu bar") || t.Contains("Apple"));
            }
        }
        Text.Use("zh-Hans");
    });
}
