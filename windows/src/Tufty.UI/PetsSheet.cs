using System.Windows;
using System.Windows.Media;
using Tufty.Core;

namespace Tufty.UI;

/// 「我的桌宠」出图用：卡片墙、几种详情（开发、自测用；按钮点了什么都不做）
public static class PetsSheet
{
    public const double Width = 760;

    public static IReadOnlyList<PetInfo> Pets(ImageSource? head)
    {
        var now = DateTime.UtcNow;
        PetInfo P(string name, PetStatus s, double hunger, double aff, PetPersonality t, int days) =>
            new(Guid.NewGuid(), name, head, hunger, aff, s) { CreatedAt = now.AddDays(-days), Personality = t, CanEditCutout = days != 0, TimesPetted = 128, FoodsEaten = 37, FilesEaten = 4 };
        return
        [
            P("小诗", PetStatus.OnDesk, 72, 46, PetPersonality.Lively, 12) with
            {
                Hat = HatKind.Beanie, Glasses = GlassesKind.Round, CanWearGlasses = true,
                Persona = new PetPersona
                {
                    Nickname = "老板", Catchphrases = ["绝了", "冲鸭", "好耶"], Style = "说话短，爱抬杠，但很照顾人",
                    Relationship = "大学室友，一起熬过很多夜", Examples = ["你又熬夜？明天别喊困啊", "饭点了，先吃饭"],
                },
            },
            P("阿柒", PetStatus.Sleeping, 18, 93, PetPersonality.Tsundere, 400) with { Style = "paper" },
            P("一个名字特别长的桌宠", PetStatus.Docked, 55, 100, PetPersonality.Lazy, 0),
            P("团团", PetStatus.Stored, 80, 8, PetPersonality.Clingy, 30) with { Style = "cat", Neck = NeckKind.Bell },
            new(Guid.NewGuid(), Text.One("app.default_pet.name"), null, 80, 30, PetStatus.OnDesk) { IsDefault = true },
        ];
    }

    /// case：wall 卡片墙 / detail 小诗 / long 名字很长 / stored 收起来的 / default 团子 / hidden 全部隐藏的卡片墙 / hiddenDetail
    /// portrait：给某只某种造型画全身照（出图工具在 Proto 里画；没有就用头像）
    public static FrameworkElement Build(string which, ImageSource? head, Func<PetInfo, PetStyle, ImageSource?>? portrait = null)
    {
        var pets = Pets(head);
        bool hidden = which.StartsWith("hidden");
        if (hidden) pets = pets.Select(p => p.Status == PetStatus.Stored ? p : p with { Status = PetStatus.Hidden }).ToList();
        var m = new PetsModel { HideKeys = ["Ctrl", "Alt", "P"] };
        if (portrait != null) m.Portrait = (id, st) => pets.FirstOrDefault(x => x.Id == id) is { } x ? portrait(x, st) : null;
        m.Update(pets, hidden);
        int open = which switch { "detail" or "hiddenDetail" => 0, "long" => 2, "stored" => 3, "default" => 4, "sleeping" => 1, _ => -1 };
        if (open >= 0) m.Open(pets[open].Id);
        var page = new PetsPage(m);
        var v = page.View;
        v.Width = Width;
        return v;
    }

    public static readonly string[] Cases = ["wall", "detail", "sleeping", "long", "stored", "default", "hidden", "hiddenDetail"];
}
