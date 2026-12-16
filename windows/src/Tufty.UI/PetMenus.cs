using System.Windows.Controls;
using Tufty.Core;

namespace Tufty.UI;

/// 右键菜单里的「造型」「装扮」子菜单：托盘面板头像、宠物屋卡片、详情页全身照共用（和 Mac DPStyleMenu / DPOutfitMenu 一样）
public static class PetMenus
{
    /// 「造型：卫衣」：每种身体一项，现在用的打勾
    public static MenuItem Style(PetInfo p, Action<PetAction> perform)
    {
        var current = BodyCatalog.Known(new PetStyle(p.Style));
        var menu = new MenuItem { Header = Text.One("panel.style.title", ("造型", BodyCatalog.Name(current))) };
        foreach (var (id, name) in BodyCatalog.All)
            menu.Items.Add(Pick(name, id == current, () => perform(new PetAction.SetStyle(p.Id, id))));
        return menu;
    }

    /// 「装扮：毛线帽」：帽子 / 眼镜 / 脖子上的各一层，第一项是「不戴」；戴了东西时最后有「全部摘掉」
    public static MenuItem Outfit(PetInfo p, Action<PetAction> perform)
    {
        var o = p.Outfit;
        var menu = new MenuItem { Header = Text.One("panel.outfit.title", ("装扮", o.Summary)) };
        void Set(Outfit n) => perform(new PetAction.SetOutfit(p.Id, n));
        menu.Items.Add(Slot(Text.One("panel.outfit.hat"), Enum.GetValues<HatKind>(), o.Hat, k => k.Name(),
            k => Set(new Outfit(k, o.Glasses, o.Neck))));
        var glasses = Slot(Text.One("panel.outfit.glasses"), Enum.GetValues<GlassesKind>(), o.Glasses, k => k.Name(),
            k => Set(new Outfit(o.Hat, k, o.Neck)));
        if (!p.CanWearGlasses)
        {
            glasses.IsEnabled = false;
            glasses.ToolTip = Text.One("pets.detail.dressUp.glasses.noEyes");
            ToolTipService.SetShowOnDisabled(glasses, true);
        }
        menu.Items.Add(glasses);
        menu.Items.Add(Slot(Text.One("panel.outfit.neck"), Enum.GetValues<NeckKind>(), o.Neck, k => k.Name(),
            k => Set(new Outfit(o.Hat, o.Glasses, k))));
        if (!o.IsEmpty)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(Pick(Text.One("panel.outfit.removeAll"), false, () => Set(new Outfit())));
        }
        return menu;
    }

    static MenuItem Slot<T>(string title, T[] all, T? current, Func<T, string> name, Action<T?> set) where T : struct, Enum
    {
        string now = current is { } c ? name(c) : Text.One("panel.outfit.none");
        var slot = new MenuItem { Header = Text.One("panel.outfit.slot", ("部位", title), ("款式", now)) };
        slot.Items.Add(Pick(Text.One("panel.outfit.none"), current == null, () => set(null)));
        foreach (var k in all)
            slot.Items.Add(Pick(name(k), current is { } cur && cur.Equals(k), () => set(k)));
        return slot;
    }

    static MenuItem Pick(string text, bool on, Action a)
    {
        var i = new MenuItem { Header = text, IsCheckable = false, IsChecked = on };
        i.Click += (_, _) => a();
        return i;
    }
}
