using System.Windows.Controls;
using Tufty.Core;
using Tufty.UI;

namespace Tufty.UI.Tests;

/// 右键「造型」「装扮」子菜单（Mac DPStyleMenu / DPOutfitMenu）
public class PetMenusTests
{
    static PetInfo Pet(Outfit o, bool eyes = true, string style = "cat") =>
        new(Guid.NewGuid(), "小诗", null, 50, 10, PetStatus.OnDesk) { Style = style, Hat = o.Hat, Glasses = o.Glasses, Neck = o.Neck, CanWearGlasses = eyes };

    static void Click(MenuItem i) => i.RaiseEvent(new System.Windows.RoutedEventArgs(MenuItem.ClickEvent));

    /// 造型：6 种，现在的打勾；点一种发「换造型」
    [Fact]
    public void StyleMenuListsEveryBody()
    {
        Sta.Run(() =>
        {
            Text.Use("zh-Hans");
            var got = new List<PetAction>();
            var p = Pet(new Outfit());
            var m = PetMenus.Style(p, got.Add);
            Assert.Equal("造型：猫猫", m.Header);
            var items = m.Items.OfType<MenuItem>().ToList();
            Assert.Equal(BodyCatalog.All.Length, items.Count);
            Assert.Equal(["猫猫"], items.Where(i => i.IsChecked).Select(i => (string)i.Header));
            Click(items[0]);
            Assert.Equal(new PetAction.SetStyle(p.Id, BodyCatalog.All[0].Id), Assert.Single(got));
        });
    }

    /// 认不出的造型（以后的新造型）按卫衣显示，和存档读法一样
    [Fact]
    public void UnknownStyleShowsAsHoodie()
    {
        Sta.Run(() =>
        {
            Text.Use("zh-Hans");
            var m = PetMenus.Style(Pet(new Outfit(), style: "robot"), _ => { });
            Assert.Equal("造型：卫衣", m.Header);
        });
    }

    /// 装扮：三层，每层第一项「不戴」；换一样只改那一样；戴了东西才有「全部摘掉」
    [Fact]
    public void OutfitMenuChangesOneSlot()
    {
        Sta.Run(() =>
        {
            Text.Use("zh-Hans");
            var got = new List<PetAction>();
            var p = Pet(new Outfit(HatKind.Beanie, null, NeckKind.Scarf));
            var m = PetMenus.Outfit(p, got.Add);
            Assert.Equal("装扮：毛线帽、围巾", m.Header);
            var slots = m.Items.OfType<MenuItem>().ToList();
            Assert.Equal(["帽子：毛线帽", "眼镜：不戴", "脖子：围巾", "全部摘掉"], slots.Select(i => (string)i.Header));
            var glasses = slots[1].Items.OfType<MenuItem>().ToList();
            Assert.Equal("不戴", glasses[0].Header);
            Assert.True(glasses[0].IsChecked);
            Click(glasses.First(i => (string)i.Header == "墨镜"));
            var set = Assert.IsType<PetAction.SetOutfit>(Assert.Single(got));
            Assert.True(set.Outfit is { Hat: HatKind.Beanie, Glasses: GlassesKind.Shades, Neck: NeckKind.Scarf });
            Click(slots[3]);
            Assert.True(((PetAction.SetOutfit)got[1]).Outfit.IsEmpty);

            var bare = PetMenus.Outfit(Pet(new Outfit()), _ => { });
            Assert.DoesNotContain(bare.Items.OfType<MenuItem>(), i => (string)i.Header == "全部摘掉");
        });
    }

    /// 照片上没找到眼睛：眼镜那层灰掉
    [Fact]
    public void NoEyesNoGlasses()
    {
        Sta.Run(() =>
        {
            Text.Use("zh-Hans");
            var m = PetMenus.Outfit(Pet(new Outfit(), eyes: false), _ => { });
            var slots = m.Items.OfType<MenuItem>().ToList();
            Assert.False(slots[1].IsEnabled);
            Assert.True(slots[0].IsEnabled && slots[2].IsEnabled);
        });
    }

    /// 戴的东西不同的两份信息不相等（界面靠这个判断要不要重搭）
    [Fact]
    public void OutfitChangesPetInfo()
    {
        var a = Pet(new Outfit(HatKind.Cap));
        Assert.NotEqual(a, a with { Hat = HatKind.Crown });
        Assert.Equal(a, a with { Hat = HatKind.Cap });
    }
}
