using System.Windows;
using Tufty.Core;

namespace Tufty.UI;

/// 设置页出图用的几种情况（开发、自测用；按钮点了什么都不做）
public static class SettingsSheet
{
    public const double Width = 640;
    public static readonly string[] Cases = ["default", "changed", "recording", "off", "taken"];

    public static SettingsState Sample => new()
    {
        ThemeID = DP.Theme.Id,
        Links = Enum.GetValues<PetLink>().Select(l => new LinkInfo(Text.KeyOf(l), l.Name(), l.Detail(), LinkSymbol(l), l.DefaultOn(), Ready: false)).ToList(),
        Sensors = [SensorRow("idle", "zzz", true), SensorRow("lateNight", "moon.stars.fill", true)],
        DataPath = @"%LOCALAPPDATA%\Tufty",
        Version = "0.1.0",
        Login = LoginState.Off,
        SystemLanguage = Text.Language,   // 出图时把这一张的语言当成系统语言（「跟随系统」不提示重开）
    };

    /// 离开时睡觉、深夜催睡那两行（名字、说明来自文字表）
    public static SensorInfo SensorRow(string id, string symbol, bool on) => new(id, Text.One($"sensor.{id}.name"), Text.One($"sensor.{id}.title"), symbol, on);

    /// 电脑联动的图标（和 Mac 的 PetLink.symbol 一样）
    public static string LinkSymbol(PetLink l) => l switch
    {
        PetLink.Heat => "thermometer.sun.fill",
        PetLink.Battery => "battery.25percent",
        PetLink.Apps => "gamecontroller.fill",
        PetLink.Copy => "doc.on.doc.fill",
        PetLink.Screenshot => "camera.viewfinder",
        PetLink.Pomodoro => "timer",
        PetLink.Downloads => "arrow.down.circle.fill",
        PetLink.Calendar => "calendar.badge.clock",
        _ => "keyboard.fill",
    };

    public static SettingsModel Model(string which)
    {
        var s = Sample;
        s = which switch
        {
            "changed" => s with
            {
                PetScale = 1.3, AutoHide = false, Reminders = ReminderFrequency.More, QuietNow = QuietReason.Fullscreen.Title(), Login = LoginState.On,
                HotKey = new HotKeySpec(40, "K", Control: true, Option: true),
                HotKeyNote = Text.One("app.settings.hot_key.taken_kept", ("快捷键", "Win+Shift+K"), ("原来的快捷键", "Ctrl+Alt+K")),
                Language = "en",
            },
            "off" => s with { HotKeyOn = false, HotKeyState = HotKeyState.Off, PetScale = 0.7, WindowPlay = false },
            "taken" => s with
            {
                HotKeyState = HotKeyState.Unavailable,
                HotKeyWhy = Text.One("app.settings.hot_key.taken", ("快捷键", WinHotKey.Display(WinHotKey.HidePetsDefault))),
            },
            _ => s,
        };
        var m = new SettingsModel(s);
        if (which == "recording")
        {
            m.StartRecording();
            m.Hold(ctrl: false, alt: true, shift: false, win: true);
            m.Press("L", ctrl: false, alt: false, shift: false, win: true);
            m.Hold(ctrl: false, alt: true, shift: false, win: true);
        }
        return m;
    }

    public static FrameworkElement Build(string which)
    {
        var v = new SettingsPage(Model(which)).View;
        v.Width = Width;
        return v;
    }
}
