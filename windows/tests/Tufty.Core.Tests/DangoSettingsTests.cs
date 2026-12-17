using System.Text.Json.Nodes;
using Tufty.Core;

namespace Tufty.Core.Tests;

/// 内置团子的造型存档（Mac dangoSettingsAreBackwardCompatible）和几种启动入口的规则
public class DangoSettingsTests
{
    [Theory]
    [InlineData("{}")]
    [InlineData("""{"defaultPetStyle":false}""")]
    [InlineData("""{"defaultPetStyle":""}""")]
    [InlineData("""{"defaultPetStyle":null}""")]
    public void MissingOrBrokenStyleFallsBackToHoodie(string json)
    {
        var s = AppSettings.From(JsonNode.Parse(json)!);
        Assert.Equal(PetStyle.Hoodie, BodyCatalog.Known(s.DefaultPetStyle));
    }

    [Fact]
    public void UnknownStyleIsKeptButShownAsHoodie()
    {
        // 以后的新造型：这一版认不出，显示成卫衣，但存回去不丢（和 Mac 一样存的是原文）
        var s = AppSettings.From(JsonNode.Parse("""{"defaultPetStyle":"future"}""")!);
        Assert.Equal(PetStyle.Hoodie, BodyCatalog.Known(s.DefaultPetStyle));
        Assert.Equal("future", s.ToJson()["defaultPetStyle"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("chibi")]
    [InlineData("suit")]
    [InlineData("uniform")]
    [InlineData("cat")]
    [InlineData("mochi")]
    [InlineData("paper")]
    public void EveryStyleSurvivesARestart(string raw)
    {
        var s = new AppSettings { DefaultPetStyle = new PetStyle(raw) };
        var restored = AppSettings.From(JsonNode.Parse(s.ToJson().ToJsonString())!);
        Assert.Equal(raw, restored.DefaultPetStyle.RawValue);
        // 别的设置不受影响
        Assert.Equal(s.PetsHidden, restored.PetsHidden);
        Assert.Equal(s.ThemeID, restored.ThemeID);
    }

    [Fact]
    public void OldSettingsKeepEverythingElse()
    {
        // 旧版本写的设置（没有 defaultPetStyle）：读进来、写回去，原有的项一个不少
        var old = JsonNode.Parse("""{"autoHide":false,"petsHidden":true,"themeID":"sakura","activePetIDs":[],"tagalongOn":true}""")!;
        var s = AppSettings.From(old);
        Assert.False(s.AutoHide);
        Assert.True(s.PetsHidden);
        Assert.Equal("sakura", s.ThemeID);
        Assert.True(s.TagalongOn);
        Assert.Equal(PetStyle.Hoodie, s.DefaultPetStyle);
        var back = s.ToJson();
        Assert.Equal("chibi", back["defaultPetStyle"]!.GetValue<string>());
        Assert.True(back["petsHidden"]!.GetValue<bool>());
    }

    // MARK: 启动入口

    static bool Pack(string p) => p.EndsWith(".tufty", StringComparison.OrdinalIgnoreCase);

    [Fact]
    public void LaunchKindsAreTellApart()
    {
        Assert.Equal(LaunchKind.Normal, LaunchRules.Classify([], isPack: Pack));
        Assert.Equal(LaunchKind.Login, LaunchRules.Classify(["--autostart"], isPack: Pack));
        Assert.Equal(LaunchKind.Login, LaunchRules.Classify(["--AUTOSTART"], isPack: Pack));
        Assert.Equal(LaunchKind.Login, LaunchRules.Classify([], packagedStartup: true, isPack: Pack));
        Assert.Equal(LaunchKind.OpenPack, LaunchRules.Classify([@"C:\a\小团子.tufty"], isPack: Pack));
        Assert.Equal(LaunchKind.Normal, LaunchRules.Classify([@"C:\a\notes.txt"], isPack: Pack));
        Assert.Equal(LaunchKind.Normal, LaunchRules.Classify(["--self-test-actions"], isPack: Pack));
    }

    [Fact]
    public void OnlyANormalLaunchRevealsHiddenPets()
    {
        Assert.True(LaunchRules.RevealAtLaunch(LaunchKind.Normal, petsHidden: true));
        Assert.False(LaunchRules.RevealAtLaunch(LaunchKind.Normal, petsHidden: false));
        Assert.False(LaunchRules.RevealAtLaunch(LaunchKind.Login, petsHidden: true));       // 开机启动尊重上次的隐藏
        Assert.False(LaunchRules.RevealAtLaunch(LaunchKind.OpenPack, petsHidden: true));    // 交给导入流程
    }

    [Fact]
    public void ASecondLaunchNeverStartsASecondApp()
    {
        Assert.Equal(DuplicateAction.ShowRunning, LaunchRules.OnDuplicate(LaunchKind.Normal));
        Assert.Equal(DuplicateAction.ForwardPack, LaunchRules.OnDuplicate(LaunchKind.OpenPack));
        Assert.Equal(DuplicateAction.Quit, LaunchRules.OnDuplicate(LaunchKind.Login));
    }
}
