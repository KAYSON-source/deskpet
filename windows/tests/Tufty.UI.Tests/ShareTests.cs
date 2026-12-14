using Tufty.Core;
using Tufty.UI;

namespace Tufty.UI.Tests;

/// 分享（Mac 版 SharePage 的 DPShare 规则、DPPetsModel 的 share / importing）
public class ShareTests
{
    public ShareTests() => Text.Use("zh-Hans");

    [Fact]
    public void FileNames()
    {
        Assert.Equal("小诗.tufty", ShareRules.FileName("小诗"));
        Assert.Equal("a-b-c-d-e-f-g-h-i.tufty", ShareRules.FileName("a/b:c\\d?e%f*g|h\"i"));
        Assert.Equal("x-y.tufty", ShareRules.FileName("x\ny"));
        Assert.Equal("隐藏.tufty", ShareRules.FileName(".隐藏"));
        Assert.Equal("桌宠.tufty", ShareRules.FileName("   "));
        Assert.Equal("桌宠.tufty", ShareRules.FileName("nul"));
        Assert.Equal("COM10.tufty", ShareRules.FileName("COM10"));     // 只有 COM1–COM9 是保留的
        Assert.Equal("团子 😺.tufty", ShareRules.FileName("团子 😺"));   // emoji 不切坏
        Assert.True(ShareRules.IsPackFile(@"C:\a\b.TUFTY") && ShareRules.IsPackFile("old.deskpet"));
        Assert.False(ShareRules.IsPackFile("b.tufty.txt") || ShareRules.IsPackFile("tufty"));
    }

    static PetInfo P(string name, bool isDefault = false) => new(Guid.NewGuid(), name, null, 50, 50, PetStatus.OnDesk) { IsDefault = isDefault };

    [Fact]
    public void ShareAndImportCardsTakeTurns()
    {
        var m = new PetsModel();
        var a = P("小诗"); var dango = P("团子", true);
        m.Update([a, dango], false);
        int changes = 0;
        m.Changed += () => changes++;
        m.StartShare(dango.Id, true);
        Assert.Null(m.Share);                         // 默认团子不能分享
        m.StartShare(a.Id, false);
        Assert.Equal(new ShareDraft(a.Id, "小诗", false), m.Share);
        var d = new ImportDraft(Guid.NewGuid(), "阿柒", "卫衣", "", ["长相"], null, [], "a.tufty");
        m.ShowImport(d);
        Assert.Null(m.Share);                         // 两张卡片不会一起出来
        Assert.Same(d, m.Importing);
        m.CancelImport();
        m.CancelImport();                             // 再关一次不算变化
        Assert.Null(m.Importing);
        Assert.Equal(3, changes);
        var n = new Notice("存好了");
        m.SetNotice(n);
        m.SetNotice(n);
        Assert.Equal(4, changes);
        Assert.NotEqual(new Notice("存好了").Id, n.Id);   // 一样的话也是新的一条（重新计时）
    }
}
