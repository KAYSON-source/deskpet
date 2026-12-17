using System.Windows.Media;
using Tufty.Core;

namespace Tufty.UI;

/// 界面用到的一只桌宠的信息（界面层不直接碰存储，由 App 填好传进来）。和 Mac 版 DPPetInfo 对应（W5 后面的页面用到的再加）
public sealed record PetInfo(Guid Id, string Name, ImageSource? Head, double Hunger, double Affection, PetStatus Status)
{
    /// 没上传照片时的默认团子（不能收起、删除、改名）
    public bool IsDefault { get; init; }
    /// 现在是哪种造型（身体模板的 id）
    public string Style { get; init; } = "hoodie";
    /// 什么时候来的（默认团子没有）
    public DateTime? CreatedAt { get; init; }
    /// 小档案：摸头次数、吃了几份零食、吃掉几个文件
    public int TimesPetted { get; init; }
    public int FoodsEaten { get; init; }
    public int FilesEaten { get; init; }
    /// 性格（默认团子是随和）
    public PetPersonality Personality { get; init; } = PetPersonality.Easygoing;
    /// 本机留着原图：能重新修图
    public bool CanEditCutout { get; init; }
    /// 人设（没有就是空的）
    public PetPersona Persona { get; init; } = new();
    /// 托盘面板第二行：在哪块屏幕的哪一边（「在主屏右侧散步」）。收起、隐藏、跟班时是 null，用心情那句
    public string? PanelLocation { get; init; }
    /// 戴着的东西（分开存三样，这样两份信息能直接比较有没有变）
    public HatKind? Hat { get; init; }
    public GlassesKind? Glasses { get; init; }
    public NeckKind? Neck { get; init; }
    public Outfit Outfit => new(Hat, Glasses, Neck);
    /// 照片上找到了眼睛：戴得上眼镜（默认团子、没找到脸的戴不上）
    public bool CanWearGlasses { get; init; }

    /// 亲密等级（亲密度每 20 点一级）
    public int Level => Bond.Level(Affection);
    public string BondTitle => Bond.Title(Level);

    /// 认识第几天（来的那天算第 1 天，按日历日算；时钟往回调了也至少是 1）；默认团子没有
    public int? DayCount(DateTime? now = null) =>
        CreatedAt is { } c ? Math.Max(1, ((now ?? DateTime.Now).Date - c.ToLocalTime().Date).Days + 1) : null;

    /// 一句话心情（和桌面上桌宠说话的口吻一致）
    public string MoodLine => Status switch
    {
        PetStatus.Sleeping => Text.One("pets.mood.sleeping"),
        PetStatus.Docked => Text.One("pets.mood.docked"),
        PetStatus.Hidden => Text.One("pets.mood.hidden"),
        PetStatus.Stored => Text.One("pets.mood.stored"),
        PetStatus.Following => Text.One("pets.mood.following"),
        _ => Hunger < 25 ? Text.One("pets.mood.hungry") : Affection > 60 ? Text.One("pets.mood.clingy") : Text.One("pets.mood.happy"),
    };
}

/// 亲密等级：只是把亲密度换个说法，不另外存（和 Mac 版 DPBond 一样）
public static class Bond
{
    public static IReadOnlyList<string> Titles => Text.Lines("pets.bond.titles");
    public static int MaxLevel => Titles.Count;

    /// 亲密度每 20 点升一级：Lv 1（0–19）… Lv 5（80–99），满 100 是 Lv 6
    public static int Level(double affection) => Math.Min(MaxLevel, 1 + (int)(Math.Max(0, affection) / 20));

    public static string Title(int level) => Titles[Math.Clamp(level, 1, MaxLevel) - 1];

    /// 还差多少亲密度升下一级（差半点也说 1）；满级 null
    public static int? ToNext(double affection)
    {
        int l = Level(affection);
        if (l >= MaxLevel) return null;
        return Math.Max(1, (int)Math.Ceiling(l * 20 - affection));
    }
}

/// 性格的图标和颜色（和 Mac 一样）
public static class PersonalityLook
{
    public static string Title(this PetPersonality p) => Text.One($"personality.{Text.KeyOf(p)}.title");
    public static string Blurb(this PetPersonality p) => Text.One($"personality.{Text.KeyOf(p)}.blurb");
    public static string Symbol(this PetPersonality p) => p switch
    {
        PetPersonality.Lively => "bolt.fill",
        PetPersonality.Lazy => "moon.zzz.fill",
        PetPersonality.Clingy => "heart.fill",
        PetPersonality.Tsundere => "crown.fill",
        _ => "leaf.fill",
    };
    public static DPColor Tint(this PetPersonality p) => p switch
    {
        PetPersonality.Lively => DP.Amber,
        PetPersonality.Lazy => DP.AccentText,
        PetPersonality.Clingy => DP.Rose,
        PetPersonality.Tsundere => DP.Brick,
        _ => DP.Sage,
    };
}

/// 界面里（托盘面板、我的桌宠）能对桌宠做的事。界面只负责「用户想干什么」，真正去做由 App 处理（和 Mac 版 DPPetAction 对应）
public abstract record PetAction
{
    public sealed record Feed(Guid Id) : PetAction;
    /// 打开和它聊天的输入框（只打开，不会自动发消息）
    public sealed record Chat(Guid Id) : PetAction;
    public sealed record ToggleSleep(Guid Id) : PetAction;
    public sealed record Recall(Guid Id, nint Display = 0, bool Pointer = false) : PetAction;
    public sealed record ApplyDesk(IReadOnlySet<Guid> Ids, DeskRoster? Expected = null) : PetAction;
    public sealed record PauseDesk(bool Paused) : PetAction;
    public sealed record ShowOnly(Guid Id) : PetAction;
    public sealed record UndoDesk : PetAction;
    public sealed record PutOnDesk(Guid Id) : PetAction;
    public sealed record PutAway(Guid Id) : PetAction;
    /// 让这只当鼠标跟班（null = 不要跟班）
    public sealed record SetFollower(Guid? Id) : PetAction;
    public sealed record Delete(Guid Id) : PetAction;
    /// 打开「我的桌宠」；带 id 就直接进那只的详情
    public sealed record ShowPets(Guid? Id) : PetAction;
    /// 隐藏 / 显示全部桌宠
    public sealed record ToggleConcealed : PetAction;
    public sealed record NewPet : PetAction;
    /// 导入桌宠包：App 弹选文件
    public sealed record ImportPack : PetAction;
    /// 分享一只：App 查一下有没有能带的人设，打开分享卡片
    public sealed record Share(Guid Id) : PetAction;
    /// 存成 .tufty 文件（App 弹存盘对话框）
    public sealed record SavePack(Guid Id, string Note, bool Persona) : PetAction;
    /// 复制成文件（去微信、QQ 里粘贴就能发出去）。Mac 上这里是系统的分享菜单
    public sealed record CopyPack(Guid Id, string Note, bool Persona) : PetAction;
    /// 打开一个桌宠包（拖进来的、双击的）
    public sealed record ImportFile(string Path) : PetAction;
    /// 确认导入（要勾了「照片里的人同意」）
    public sealed record ConfirmImport(Guid Draft, bool Consented) : PetAction;
    /// 在文件资源管理器里显示这个文件
    public sealed record RevealFile(string Path) : PetAction;
    /// 齿轮：打开设置页
    public sealed record Settings : PetAction;
    /// 改名（已经整理过，见 PetsModel.CleanName）
    public sealed record Rename(Guid Id, string Name) : PetAction;
    /// 换性格
    public sealed record SetPersonality(Guid Id, PetPersonality Personality) : PetAction;
    /// 换造型（身体模板）
    public sealed record SetStyle(Guid Id, PetStyle Style) : PetAction;
    /// 换装扮（整套给出：要摘掉哪样就把那样设成 null）
    public sealed record SetOutfit(Guid Id, Outfit Outfit) : PetAction;
    /// 改人设（已经整理过）
    public sealed record SetPersona(Guid Id, PetPersona Persona) : PetAction;
    /// 试听：桌面上的它按人设说一句
    public sealed record TryPersona(Guid Id) : PetAction;
    /// 番茄钟的按钮
    public sealed record Pomodoro(PomodoroCommand Command) : PetAction;
    /// 重新修图（打开只有「修图」「头部」两步的向导）
    public sealed record EditCutout(Guid Id) : PetAction;
}

/// 托盘面板的状态（和 Mac 版 DPMenuModel 一样）。App 打开面板时、面板开着时定时把最新的桌宠信息填进来
public sealed partial class PanelModel
{
    public IReadOnlyList<PetInfo> Pets { get; private set; } = [];
    public bool Concealed { get; private set; }
    public Guid? SelectedId { get; private set; }
    /// 隐藏的快捷键（没开 / 注册失败就是 null，面板上不显示）
    public IReadOnlyList<string>? HideKeys { get; set; }
    /// 鼠标跟班做好了没有（W7 之前不显示那一行）
    public bool CanFollow { get; set; }
    /// 这几个页面做好了没有（没做好的按钮不摆出来，免得点了没反应）：我的桌宠、设置、新建一只
    public bool HasPetsPage { get; set; } = true;
    public bool HasSettingsPage { get; set; } = true;
    public bool HasCreate { get; set; } = true;
    /// 番茄钟那一块；番茄钟在设置里关掉了是 null（不显示）
    public PomodoroInfo? Pomodoro { get; private set; }
    /// 用户点了什么
    public Func<IReadOnlyList<(nint Handle, string Name)>> Displays { get; set; } = () => [];
    public Action<PetAction> Perform { get; set; } = _ => { };
    /// 内容变了（面板重新搭）
    public event Action? Changed;
    bool filled;

    /// 填入最新状态。选中的那只还在就继续选它，不在了（被删掉了）就选桌面上的第一只
    public void Update(IReadOnlyList<PetInfo> pets, bool concealed)
    {
        // 保留已有头像顺序，新成员追加到尾部。
        if (filled)
        {
            // 空档动作测试会临时放两只共用默认 ID 的团子，排序时取首次出现的位置。
            var order = new Dictionary<Guid, int>();
            foreach (var pet in Pets) order.TryAdd(pet.Id, order.Count);
            pets = pets.OrderBy(p => order.GetValueOrDefault(p.Id, int.MaxValue)).ToArray();
        }
        if (initial != null && !initial.Matches(pets, concealed)) ResetDraft();
        // 面板开着时每半秒填一次：看得见的东西没变就不通知（不然整块重搭，鼠标悬停的样子、提示都会闪掉）
        if (concealed == Concealed && pets.SequenceEqual(Pets) && Pick(SelectedId, pets) == SelectedId && filled) return;
        // 管理页只显示头像、名字和状态。饱食度、位置刷新不打断正在滚动或按空格的用户。
        bool sameRows = Draft != null && Pets.Select(p => (p.Id, p.Name, p.Head, p.Status))
            .SequenceEqual(pets.Select(p => (p.Id, p.Name, p.Head, p.Status)));
        filled = true;
        Pets = pets;
        Concealed = concealed;
        SelectedId = Pick(SelectedId, pets);
        if (!sameRows) Changed?.Invoke();
    }

    public void SetPomodoro(PomodoroInfo? p)
    {
        if (p == Pomodoro) return;
        Pomodoro = p;
        if (Draft != null) return;
        Changed?.Invoke();
    }

    public void Select(Guid id)
    {
        if (Dirty || !Pets.Any(p => p.Id == id) || (SelectedId == id && Draft == null)) return;
        ResetDraft();
        SelectedId = id;
        Changed?.Invoke();
    }

    public PetInfo? Selected => Pets.FirstOrDefault(p => p.Id == SelectedId);

    /// 底部头像：四只以内全摆出来；五只及以上摆三只（选中的那只一定在里面），剩下的收进「+N」列表（和 Mac visiblePets 一样）
    public IReadOnlyList<PetInfo> VisiblePets
    {
        get
        {
            if (Pets.Count <= 4) return Pets;
            var first = Pets.Take(3).ToList();
            if (Selected is { } sel && !first.Any(p => p.Id == sel.Id)) first[2] = sel;
            return first;
        }
    }
    public IReadOnlyList<PetInfo> MorePets
    {
        get
        {
            var shown = VisiblePets.Select(p => p.Id).ToHashSet();
            return Pets.Where(p => !shown.Contains(p.Id)).ToList();
        }
    }

    /// 「在主屏右侧」「在副屏中间散步」：fraction = 脚在这块屏幕上从左往右的位置（0–1），和 Mac position 一样分三段
    public static string Position(double fraction, bool primary, bool walking)
    {
        string side = fraction < 1.0 / 3 ? "Left" : fraction > 2.0 / 3 ? "Right" : "Center";
        string label = Text.One($"panel.sticker.{(primary ? "main" : "other")}{side}");
        return walking ? Text.One("panel.sticker.walking", ("位置", label)) : label;
    }

    /// 桌面上有几只（藏着的也算；最后一只不能收起）
    public int OnDeskCount => OnDesk(Pets);
    /// 现在当跟班的那只的名字（没有就是 null）
    public string? FollowerName => Pets.FirstOrDefault(p => p.Status == PetStatus.Following)?.Name;

    public static int OnDesk(IEnumerable<PetInfo> pets) => pets.Count(p => p.Status.IsOnDesk() || p.Status == PetStatus.Hidden);

    public static Guid? Pick(Guid? current, IReadOnlyList<PetInfo> pets)
    {
        if (current is { } c && pets.Any(p => p.Id == c)) return c;
        return (pets.FirstOrDefault(p => p.Status.IsOnDesk() || p.Status == PetStatus.Hidden) ?? pets.FirstOrDefault())?.Id;
    }

    /// 能不能收起：默认团子不能；已经收起的不能；桌面上只剩这一只不能（和 Mac 版 DPPetsModel.canPutAway 一样）
    public static bool CanPutAway(PetInfo p, IReadOnlyList<PetInfo> pets) =>
        !p.IsDefault && p.Status != PetStatus.Stored && OnDesk(pets) > 1;

    /// 选中的这只下面显示什么
    public enum Body
    {
        /// 全部隐藏了：按钮灰掉，切回「显示」才能用
        Concealed,
        /// 收起来了：一个「放到桌面上」
        Stored,
        /// 在桌面上：四个快捷按钮
        Actions,
        /// 在桌面上、睡着：四个快捷按钮，第二个是「叫醒」
        ActionsSleeping,
    }

    public static Body BodyFor(PetInfo? pet, bool concealed)
    {
        if (concealed && pet?.Status != PetStatus.Stored) return Body.Concealed;
        if (pet == null) return Body.Concealed;
        if (pet.Status == PetStatus.Stored) return Body.Stored;
        return pet.Status == PetStatus.Sleeping ? Body.ActionsSleeping : Body.Actions;
    }
}
