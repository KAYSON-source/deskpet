using Tufty.Core;

namespace Tufty.Stage.Tests;

/// 全局快捷键在 Windows 上怎么按（存档里是 Mac 的格式）
public class WinHotKeyTests
{
    [Fact]
    public void WindowsDefaultIsWinAltH()
    {
        Assert.Equal("Win+Alt+H", WinHotKey.Display(WinHotKey.HidePetsDefault));
        Assert.Null(WinHotKey.HidePetsDefault.Problem);                 // Mac 那边读到也是能用的键（⌥⌘H）
        var (mods, vk) = WinHotKey.ToWin32(WinHotKey.HidePetsDefault)!.Value;
        Assert.Equal(WinHotKey.MOD_WIN | WinHotKey.MOD_ALT | WinHotKey.MOD_NOREPEAT, mods);
        Assert.Equal((uint)'H', vk);
    }

    [Fact]
    public void MacDefaultBecomesTheWindowsDefaultOthersStay()
    {
        Assert.Equal(WinHotKey.HidePetsDefault, WinHotKey.Effective(HotKeySpec.HidePetsDefault));
        Assert.Equal(WinHotKey.HidePetsDefault, WinHotKey.Effective(new AppSettings().HideHotKey));     // 新装的
        var mine = new HotKeySpec(2, "D", Control: true, Shift: true);
        Assert.Equal(mine, WinHotKey.Effective(mine));
    }

    [Fact]
    public void ModifiersMapOneToOne()
    {
        var all = new HotKeySpec(0, "A", Control: true, Option: true, Shift: true, Command: true);
        Assert.Equal(WinHotKey.MOD_CONTROL | WinHotKey.MOD_ALT | WinHotKey.MOD_SHIFT | WinHotKey.MOD_WIN | WinHotKey.MOD_NOREPEAT,
                     WinHotKey.ToWin32(all)!.Value.Mods);
        Assert.Equal("Win+Ctrl+Alt+Shift+A", WinHotKey.Display(all));
    }

    [Theory]
    [InlineData("A", 0x41u)]
    [InlineData("z", 0x5Au)]
    [InlineData("7", 0x37u)]
    [InlineData("F1", 0x70u)]
    [InlineData("F12", 0x7Bu)]
    [InlineData("F20", 0x83u)]
    [InlineData("空格", 0x20u)]
    [InlineData("←", 0x25u)]
    public void KeysMapToWindowsKeyCodes(string key, uint vk) => Assert.Equal(vk, WinHotKey.Vk(key));

    [Theory]
    [InlineData("⇥")]
    [InlineData("F21")]
    [InlineData("")]
    [InlineData("é")]
    public void UnknownKeysAreRefused(string key)
    {
        Assert.Null(WinHotKey.Vk(key));
        Assert.Null(WinHotKey.ToWin32(new HotKeySpec(0, key, Option: true)));
    }

    [Fact]
    public void SavedFormatRoundTripsLikeMac()
    {
        var s = new AppSettings { HideHotKey = WinHotKey.HidePetsDefault };
        var back = AppSettings.From(System.Text.Json.Nodes.JsonNode.Parse(s.ToJson().ToJsonString())!);   // 和真的存档一样：写成文字再读回来
        Assert.Equal(WinHotKey.HidePetsDefault, back.HideHotKey);
        Assert.Equal("{\"keyCode\":4,\"key\":\"H\",\"control\":false,\"option\":true,\"shift\":false,\"command\":true}",
                     WinHotKey.HidePetsDefault.ToJson().ToJsonString());
    }
}
