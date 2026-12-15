using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Tufty.Core;
using Tufty.UI;

namespace Tufty.UI.Tests;

/// 聊天输入框、设置页「会说话」（照着 Mac 版 ChatBoxTests.swift，加上设置页的几条）
public class VoiceUiTests
{
    public VoiceUiTests() => Text.Use("zh-Hans");

    static readonly Rect Work = new(0, 0, 1440, 800);
    static readonly Size Box = new(302, 70);     // 270 宽的框 + 两边各 16 的阴影边

    /// 输入框摆在桌宠右边，竖着对准身子中间
    [Fact]
    public void SitsRightOfPet()
    {
        var body = new Rect(500, 560, 120, 160);
        var f = ChatBox.Frame(Box, body, Work, 16);
        Assert.Equal(body.Right + 4, f.Left + 16);
        Assert.True(Math.Abs((f.Top + f.Height / 2) - (body.Top + body.Height / 2)) <= 1);
    }

    /// 右边放不下就放左边；贴着屏幕底也不出屏幕；躲在边上的也不出屏幕
    [Fact]
    public void FlipsAndStaysOnScreen()
    {
        var body = new Rect(1300, 740, 120, 60);
        var f = ChatBox.Frame(Box, body, Work, 16);
        Assert.Equal(body.Left - 4, f.Right - 16);
        Assert.True(f.Bottom - 16 <= Work.Bottom - 4);
        var edge = new Rect(-30, 250, 100, 150);
        var g = ChatBox.Frame(Box, edge, Work, 16);
        Assert.True(g.Left + 16 >= Work.Left + 4 && g.Right - 16 <= Work.Right - 4);
        // 150% 缩放：间隔、离边的距离跟着放大
        var h = ChatBox.Frame(new Size(453, 105), new Rect(500, 300, 180, 240), new Rect(0, 0, 2160, 1200), 24, 1.5);
        Assert.Equal(500 + 180 + 6, h.Left + 24);
    }

    /// 发送：空的不发、发完清空、等回话时不能再发
    [Fact]
    public void ModelSend()
    {
        var m = new ChatModel();
        var sent = new List<string>();
        m.OnSend = sent.Add;
        m.Text = "   ";
        Assert.False(m.CanSend);
        m.Send();
        m.Text = " 在吗 ";
        m.Send();
        Assert.Equal(["在吗"], sent);
        Assert.Equal("", m.Text);
        m.Waiting = true;
        m.Text = "还在吗";
        Assert.False(m.CanSend);
        m.Send();
        Assert.Equal(["在吗"], sent);
        Assert.Equal("还在吗", m.Text);
    }

    /// 输入框：回车发送、等回话时换成三个点、下面一行小字和「去设置」
    [Fact]
    public void BoxBuilds() => Sta.Run(() =>
    {
        var m = new ChatModel { PetName = "小诗" };
        var sent = new List<string>();
        m.OnSend = sent.Add;
        bool went = false;
        m.OnNoteAction = () => went = true;
        var box = new ChatBox(m);
        var v = box.View;
        v.Measure(new Size(400, 400));
        v.Arrange(new Rect(v.DesiredSize));
        Assert.Equal(ChatBox.Width, v.Width);
        Assert.NotNull(box.Input);
        Assert.Equal("跟小诗说的话", AutomationProperties.GetName(box.Input!));
        box.Input!.Text = "你好";
        Assert.Equal("你好", m.Text);
        Assert.True(m.CanSend);
        m.Send();
        Assert.Equal(["你好"], sent);
        m.Waiting = true;
        Assert.Contains(Descendants(box.View), e => AutomationProperties.GetName(e) == "小诗在想");
        m.Waiting = false;
        m.Note = "现在用内置台词回你";
        m.NoteAction = "去设置";
        var go = Descendants(box.View).OfType<Button>().First(b => AutomationProperties.GetName(b) == "去设置");
        go.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.True(went);
    });

    /// 设置页：先在界面上改（不等 App）
    [Fact]
    public void ModelUpdatesVoiceRightAway()
    {
        var m = new SettingsModel();
        var done = new List<SettingsAction>();
        m.Perform = done.Add;
        m.Send(new SettingsAction.SetVoiceOn(true));
        m.Send(new SettingsAction.SetVoiceEngine(VoiceEngineKind.Claude));
        m.Send(new SettingsAction.SetVoiceModel(ClaudeModel.Haiku));
        m.Send(new SettingsAction.SetVoiceCap(null));
        m.Send(new SettingsAction.SetVoiceShare(true));
        var v = m.State.Voice;
        Assert.True(v.On && v.Engine == VoiceEngineKind.Claude && v.Model == ClaudeModel.Haiku && v.DailyCap == null && v.ShareDetails);
        m.State = m.State with { Voice = v with { TryResult = new VoiceTry(true, "小诗：嗨"), ChatCount = 4 } };
        m.Send(new SettingsAction.TryVoice());
        Assert.True(m.State.Voice.Trying && m.State.Voice.TryResult == null);
        m.Send(new SettingsAction.ClearChats());
        Assert.Equal(0, m.State.Voice.ChatCount);
        Assert.Equal(7, done.Count);
    }

    /// 状态里的列表变了也算变了（台词本、跟班的选项）
    [Fact]
    public void StateEqualityLooksInsideLists()
    {
        var a = new SettingsState { Voice = new VoiceInfo { Books = [new BookInfo("x", "小诗") { Count = 3 }] } };
        var b = a with { Voice = a.Voice with { Books = [new BookInfo("x", "小诗") { Count = 3 }] } };
        Assert.True(a.Equals(b));
        var c = a with { Voice = a.Voice with { Books = [new BookInfo("x", "小诗") { Count = 4 }] } };
        Assert.False(a.Equals(c));
        Assert.False(a.Equals(a with { TagalongID = Guid.NewGuid() }));
    }

    /// 台词本那一行的说法
    [Fact]
    public void BookStatus()
    {
        Assert.Equal("还没有，先用内置台词", new BookInfo("x", "小诗").Status);
        Assert.Equal("", new BookInfo("x", "小诗") { Writing = true }.Status);
        var b = new BookInfo("x", "小诗") { Count = 12, Written = "今天 10:32 写好（假模型）", Usable = true };
        Assert.Equal("12 句 · 今天 10:32 写好（假模型）", b.Status);
        Assert.StartsWith("先用旧的 12 句", (b with { Failed = "连不上网" }).Status);
        Assert.Contains("太旧了", (b with { Usable = false }).Status);
    }

    /// 设置页「会说话」：关着只有开关；开着、填 Key、试一试、看看会发什么、问清空，每种都搭得出来
    [Fact]
    public void SectionBuildsInEveryState() => Sta.Run(() =>
    {
        var m = new SettingsModel();
        var page = new SettingsPage(m);
        Assert.DoesNotContain(Names(page.View), n => n == "试一试");
        var books = new List<BookInfo>
        {
            new("a", "小诗") { Count = 12, Written = "今天 10:32 写好（假模型）", Usable = true, Sample = ["文件到了", "10:30 有会"] },
            new("b", "团子") { Writing = true },
            new("c", "阿福") { Failed = "连不上网" },
        };
        foreach (var engine in Enum.GetValues<VoiceEngineKind>())
            foreach (var key in new string?[] { null, "sk-ant-…1a2b" })
            {
                m.State = new SettingsState
                {
                    Voice = new VoiceInfo
                    {
                        On = true, Engine = engine, KeyMasked = key, KeyNote = key == null ? "看起来不像 API Key" : null,
                        LocalWhy = "这台电脑上用不了", Books = books, ChatCount = 5, Fake = key == null,
                        TryResult = new VoiceTry(key != null, "小诗：嗨", "假模型 · 0.4 秒"), Preview = key == null ? null : "发给：……",
                    },
                };
                var names = Names(page.View).ToList();
                Assert.Contains("试一试", names);
                Assert.Contains("现在重写", names);
                Assert.Equal(engine == VoiceEngineKind.Claude, names.Contains("每天最多花"));
                Assert.Equal(engine == VoiceEngineKind.Claude && key == null, names.Contains("Claude API Key"));
            }
        page.AskClearChats();
        Assert.Contains("清空全部桌宠的聊天记录？", Names(page.View));
        page.ScrollToVoice();
    });

    /// 价钱：聊一句、写一本台词本大概多少；上限的说法
    [Fact]
    public void Prices()
    {
        Assert.StartsWith("约 $0.0", SettingsPage.PerChat(ClaudeModel.Opus));
        Assert.Equal("$1（约 7 元）", SettingsPage.CapTitle(1));
        Assert.Equal("$0.3（约 2 元）", SettingsPage.CapTitle(0.3));
        Assert.Equal("不设上限", SettingsPage.CapTitle(null));
        Assert.StartsWith("$0.0", SettingsPage.PerBook(ClaudeModel.Opus));
    }

    static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        if (root is FrameworkElement fe) { fe.Measure(new Size(800, 4000)); fe.Arrange(new Rect(fe.DesiredSize)); }
        var stack = new Stack<DependencyObject>([root]);
        while (stack.Count > 0)
        {
            var d = stack.Pop();
            yield return d;
            foreach (var c in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()) stack.Push(c);
        }
    }

    static IEnumerable<string> Names(DependencyObject root) => Descendants(root).Select(AutomationProperties.GetName).Where(n => !string.IsNullOrEmpty(n));
}
