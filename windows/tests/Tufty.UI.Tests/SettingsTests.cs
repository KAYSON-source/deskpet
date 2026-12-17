using System.Windows.Input;
using Tufty.Core;
using Tufty.UI;

namespace Tufty.UI.Tests;

/// Mac Tests/PetUITests/SettingsModelTests.swift 的移植（鼠标跟班那个等 W7），加上 Windows 的快捷键录制
public class SettingsModelTests
{
    public SettingsModelTests() => Text.Use("zh-Hans");

    static (SettingsModel, List<SettingsAction>) Model()
    {
        var sent = new List<SettingsAction>();
        var m = new SettingsModel(SettingsSheet.Sample) { Perform = sent.Add };
        return (m, sent);
    }

    [Fact]
    public void SendUpdatesStateRightAwayAndForwards()
    {
        var (m, sent) = Model();
        m.Send(new SettingsAction.SetPetScale(1.33, false));
        Assert.Equal(1.35, m.State.PetScale);                     // 夹住、对齐
        m.Send(new SettingsAction.SetAutoHide(false));
        m.Send(new SettingsAction.SetReminders(ReminderFrequency.More));
        m.Send(new SettingsAction.SetLink("heat", false));
        m.Send(new SettingsAction.SetTheme("matcha"));
        Assert.True(!m.State.AutoHide && m.State.Reminders == ReminderFrequency.More && m.State.ThemeID == "matcha");
        Assert.False(m.State.Links.First(l => l.Id == "heat").IsOn);
        Assert.Equal<SettingsAction>([new SettingsAction.SetPetScale(1.33, false), new SettingsAction.SetAutoHide(false),
            new SettingsAction.SetReminders(ReminderFrequency.More), new SettingsAction.SetLink("heat", false), new SettingsAction.SetTheme("matcha")], sent);
    }

    [Fact]
    public void RecordingRejectsBadKeysAndAcceptsGoodOne()
    {
        var (m, sent) = Model();
        m.StartRecording();
        Assert.True(m.Recording);
        Assert.Equal<SettingsAction>([new SettingsAction.RecordingHotKey(true)], sent);
        Assert.False(m.Press("C", ctrl: true, alt: false, shift: false, win: false));
        Assert.True(m.Recording && m.RecordProblem?.Contains("Ctrl+C") == true, m.RecordProblem);
        Assert.False(m.Press("L", ctrl: false, alt: false, shift: false, win: true));
        Assert.Contains("Win+L", m.RecordProblem);
        Assert.False(m.Press(null, ctrl: true, alt: true, shift: false, win: false));     // 认不出的键（标点）
        Assert.Equal(Text.One("win.hotKey.problem.key"), m.RecordProblem);
        Assert.True(m.Press("K", ctrl: false, alt: true, shift: false, win: true));
        var k = new HotKeySpec(40, "K", Option: true, Command: true);
        Assert.True(!m.Recording && m.RecordProblem == null && m.State.HotKey == k);
        Assert.Equal<SettingsAction>([new SettingsAction.RecordingHotKey(false), new SettingsAction.SetHotKey(k)], sent.TakeLast(2));
        m.CancelRecording();                                       // 没在录：什么都不做
        Assert.Equal(3, sent.Count);
    }

    [Fact]
    public void CancelOrSwitchingOffEndsRecording()
    {
        var (m, sent) = Model();
        m.StartRecording();
        m.Press("Esc", false, false, false, false);                // Esc = 算了
        Assert.False(m.Recording);
        Assert.Equal<SettingsAction>([new SettingsAction.RecordingHotKey(true), new SettingsAction.RecordingHotKey(false)], sent);
        m.StartRecording();
        m.Send(new SettingsAction.SetHotKeyOn(false));
        Assert.True(!m.Recording && !m.State.HotKeyOn);
        Assert.Equal<SettingsAction>([new SettingsAction.RecordingHotKey(false), new SettingsAction.SetHotKeyOn(false)], sent.TakeLast(2));
    }

    [Fact]
    public void RecordingSameKeyAgainDoesNotResend()
    {
        var (m, sent) = Model();
        m.StartRecording();
        Assert.True(m.Record(WinHotKey.HidePetsDefault));
        Assert.DoesNotContain(new SettingsAction.SetHotKey(WinHotKey.HidePetsDefault), sent);
    }

    [Fact]
    public void RecorderNamesKeysLikeTheKeyboard()
    {
        Assert.Equal("P", SettingsPage.KeyName(Key.P));
        Assert.Equal("1", SettingsPage.KeyName(Key.D1));
        Assert.Equal("1", SettingsPage.KeyName(Key.NumPad1));
        Assert.Equal("F5", SettingsPage.KeyName(Key.F5));
        Assert.Equal("空格", SettingsPage.KeyName(Key.Space));
        Assert.Equal("←", SettingsPage.KeyName(Key.Left));
        Assert.Equal("Esc", SettingsPage.KeyName(Key.Escape));
        Assert.Null(SettingsPage.KeyName(Key.OemComma));
        // 存档用 Mac 的按键编号：两边能互读
        Assert.Equal(new HotKeySpec(35, "P", Control: true, Option: true), WinHotKey.Spec("P", ctrl: true, alt: true, shift: false, win: false));
        Assert.Equal(18, WinHotKey.MacKeyCode("1"));
        Assert.Equal(96, WinHotKey.MacKeyCode("F5"));
        Assert.Equal(49, WinHotKey.MacKeyCode("空格"));
        Assert.Equal(123, WinHotKey.MacKeyCode("←"));
        Assert.Equal(4, WinHotKey.MacKeyCode("H"));                 // 和 Windows 默认 Win+Alt+H 存的一样
    }

    [Fact]
    public void SectionsWorkInBothLayouts() => Sta.Run(() =>
    {
        var (model, _) = Model();
        var page = new SettingsPage(model);
        foreach (int width in new[] { 600, 900, 640 })
        {
            var size = new System.Windows.Size(width, 540);
            page.View.Measure(size);
            page.View.Arrange(new System.Windows.Rect(size));
            page.View.UpdateLayout();
            Assert.Equal(width >= 760, page.Wide);
            page.Navigate(0);
            double start = page.Offset;
            page.ScrollToVoice();
            Assert.True(page.Offset > start);
            double voice = page.Offset;
            page.Navigate(5);
            Assert.True(page.Offset > voice);
        }
    });

    [Fact]
    public void MotionRespectsDisabledAndReducedAnimation()
    {
        Assert.Equal((1d, -2d), ButtonFeedback.Motion(true, true, false, true, true));
        Assert.Equal((0.97, 0d), ButtonFeedback.Motion(true, true, true, true, true));
        Assert.Equal((1d, 0d), ButtonFeedback.Motion(true, true, true, true, false));
        Assert.Equal((1d, 0d), ButtonFeedback.Motion(false, true, true, true, true));
    }

    [Fact]
    public void SegmentReportsSelectionAndShortcut() => Sta.Run(() =>
    {
        var row = UI.ShowHideSwitch(true, ["Ctrl", "P"]);
        Assert.Equal(Text.One("ui.showHide.value.hidden"), System.Windows.Automation.AutomationProperties.GetItemStatus(row.Children[0]));
        Assert.Contains("Ctrl+P", System.Windows.Automation.AutomationProperties.GetName(row.Children[1]));
        Assert.Equal(Text.One("ui.followSwitch.value.following"), System.Windows.Automation.AutomationProperties.GetItemStatus(UI.FollowSwitch(true)));
    });

    [Fact]
    public void HeldModifiersShowWhileRecording() => Sta.Run(() =>
    {
        var (m, _) = Model();
        var page = new SettingsPage(m);
        m.StartRecording();
        page.HandleKey(Key.LeftAlt, ModifierKeys.Alt | ModifierKeys.Windows, down: true);
        Assert.Equal(["Win", "Alt"], m.HeldModifiers);
        page.HandleKey(Key.J, ModifierKeys.Alt | ModifierKeys.Windows, down: true);
        Assert.Equal(new HotKeySpec(38, "J", Option: true, Command: true), m.State.HotKey);
        Assert.False(m.Recording);
        Assert.False(page.HandleKey(Key.J, ModifierKeys.Alt, down: true));   // 不在录：不吃键
    });

    [Fact]
    public void HotKeyDetailExplainsEachState()
    {
        var s = SettingsSheet.Sample;
        Assert.Contains("Win+Alt+H", s.HotKeyDetail);
        Assert.Contains("托盘", (s with { HotKeyState = HotKeyState.Off }).HotKeyDetail);
        Assert.Equal("被占用了", (s with { HotKeyState = HotKeyState.Unavailable, HotKeyWhy = "被占用了" }).HotKeyDetail);
    }

    [Fact]
    public void LanguageNeedsRelaunchOnlyWhenItWouldChange()
    {
        var s = SettingsSheet.Sample with { SystemLanguage = "zh-CN" };
        Assert.False(s.LanguageNeedsRelaunch);                      // 跟随系统 = 现在的中文
        Assert.False((s with { Language = "zh-Hans" }).LanguageNeedsRelaunch);
        Assert.True((s with { Language = "en" }).LanguageNeedsRelaunch);
        Assert.True((s with { SystemLanguage = "ko-KR" }).LanguageNeedsRelaunch);
        Assert.Equal([null, "zh-Hans", "ko", "en"], SettingsState.LanguageChoices);
    }

    [Fact]
    public void StateOnlyNotifiesWhenSomethingChanged()
    {
        var (m, _) = Model();
        int n = 0;
        m.Changed += () => n++;
        m.State = SettingsSheet.Sample;                              // 一样的（列表也一样）
        Assert.Equal(0, n);
        m.State = SettingsSheet.Sample with { Version = "0.2.0" };
        Assert.Equal(1, n);
    }
}

public class SettingsPageTests
{
    [Fact]
    public void EveryCaseBuildsInEveryLanguage() => Sta.Run(() =>
    {
        foreach (var lang in Text.All)
        {
            Text.Use(lang);
            foreach (var c in SettingsSheet.Cases)
            {
                var v = SettingsSheet.Build(c);
                v.Measure(new System.Windows.Size(SettingsSheet.Width, double.PositiveInfinity));
                v.Arrange(new System.Windows.Rect(v.DesiredSize));
                v.UpdateLayout();
                var texts = PanelViewTests.Find<System.Windows.Controls.TextBlock>(v).Select(t => t.Text).ToList();
                Assert.Contains(Text.One("settings.links.title"), texts);
                Assert.DoesNotContain(texts, t => t.Contains("Mac") || t.Contains('⌘') || t.Contains('⌥'));
                if (c == "recording") Assert.Contains(Text.One("win.hotKey.problem.winOnly", ("快捷键", "Win+L")), texts);
            }
        }
        Text.Use("zh-Hans");
    });
}
