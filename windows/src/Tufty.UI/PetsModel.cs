using System.Windows.Media;
using Tufty.Core;

namespace Tufty.UI;

/// 「我的桌宠」窗口的状态（和 Mac 版 DPPetsModel 一样）：所有桌宠、现在看的是卡片墙还是某一只的详情。
/// 界面只发 PetAction，App 做完再把最新的桌宠列表 Update 回来
public sealed class PetsModel
{
    public IReadOnlyList<PetInfo> Pets { get; private set; } = [];
    public bool Concealed { get; private set; }
    /// 正在看哪一只的详情；null = 卡片墙
    public Guid? OpenId { get; private set; }
    public IReadOnlyList<string>? HideKeys { get; set; }
    public Func<IReadOnlyList<(nint Handle, string Name)>> Displays { get; set; } = () => [];
    public Action<PetAction> Perform { get; set; } = _ => { };
    /// 新建一只、导入做好了没有（没做好的按钮不摆出来）
    public bool HasCreate { get; set; } = true;
    public bool HasImport { get; set; } = true;
    /// 详情页显示「鼠标跟班」那一行
    public bool CanFollow { get; set; }
    /// 某一只穿某种造型站着的全身照（App 渲染、记住；没有就用头像）。和 Mac DPPetsModel.portrait 一样
    public Func<Guid, PetStyle, ImageSource?> Portrait { get; set; } = (_, _) => null;
    /// 内容变了（页面重搭）
    public event Action? Changed;
    bool filled;
    public bool CanUndo { get; private set; }
    public void SetUndo(bool value)
    {
        if (CanUndo == value) return;
        CanUndo = value;
        Changed?.Invoke();
    }

    /// 填入最新状态。正在看的那只不在了（被删掉了）就回到卡片墙。看得见的没变就不通知
    public void Update(IReadOnlyList<PetInfo> pets, bool concealed)
    {
        Guid? open = OpenId is { } id && pets.Any(p => p.Id == id) ? id : null;
        if (filled && concealed == Concealed && open == OpenId && pets.SequenceEqual(Pets)) return;
        filled = true;
        Pets = pets;
        Concealed = concealed;
        OpenId = open;
        Changed?.Invoke();
    }

    /// 信息没变、但画出来的图变了（全身照补上了眼镜）：重搭一次
    public void Redraw() { if (filled) Changed?.Invoke(); }

    /// 进某一只的详情；null = 回卡片墙（不存在的 id 也是回卡片墙）
    public void Open(Guid? id)
    {
        Guid? to = id is { } g && Pets.Any(p => p.Id == g) ? g : null;
        if (to == OpenId) return;
        OpenId = to;
        Changed?.Invoke();
    }

    public PetInfo? Opened => Pets.FirstOrDefault(p => p.Id == OpenId);

    // MARK: 分享、导入（和 Mac 版 DPPetsModel 的 share / importing / notice 一样）

    /// 正在分享哪一只（卡片开着）
    public ShareDraft? Share { get; private set; }
    /// 朋友发来的、正在确认要不要导入的
    public ImportDraft? Importing { get; private set; }
    /// 底部的提示
    public Notice? Notice { get; private set; }
    /// 正拖着桌宠包在窗口上
    public bool Dropping { get; private set; }

    /// 开始分享（默认团子不行）。canShareVoice：有能带的人设
    public void StartShare(Guid id, bool canShareVoice)
    {
        if (Pets.FirstOrDefault(p => p.Id == id) is not { IsDefault: false } p) return;
        Importing = null;
        Share = new ShareDraft(id, p.Name, canShareVoice);
        Changed?.Invoke();
    }

    public void CancelShare() { if (Share == null) return; Share = null; Changed?.Invoke(); }

    /// 弹出导入确认卡片（分享卡片收起）
    public void ShowImport(ImportDraft d) { Share = null; Importing = d; Changed?.Invoke(); }

    public void CancelImport() { if (Importing == null) return; Importing = null; Changed?.Invoke(); }

    public void SetNotice(Notice? n) { if (n == Notice) return; Notice = n; Changed?.Invoke(); }

    public void SetDropping(bool on) { if (on == Dropping) return; Dropping = on; Changed?.Invoke(); }

    /// 能不能分享（默认团子不行）
    public static bool CanShare(PetInfo p) => !p.IsDefault;

    /// 卡片墙标题下面那行：「3 只 · 2 只在桌面上」
    public static string Summary(IReadOnlyList<PetInfo> pets, bool concealed)
    {
        int n = pets.Count;
        if (n == 0) return Text.One("pets.summary.none");
        if (concealed) return Text.One("pets.summary.concealed", ("个数", $"{n}"));
        int desk = PanelModel.OnDesk(pets);
        if (desk == n) return n == 1 ? Text.One("pets.summary.one") : Text.One("pets.summary.allOnDesk", ("个数", $"{n}"));
        return Text.One("pets.summary.someOnDesk", ("个数", $"{n}"), ("桌面上个数", $"{desk}"));
    }

    /// 名字最长几个字（气泡里会说「换 XX 上场啦」，太长不好看）
    public const int MaxNameLength = 12;

    /// 整理用户输入的名字：去掉首尾空白、换行变空格、太长截断。整理完是空的返回 null（不改名）
    public static string? CleanName(string raw)
    {
        var one = string.Join(" ", raw.Split(["\r\n", "\n", "\r"], StringSplitOptions.None)).Trim();
        if (one.Length == 0) return null;
        // 按「字」截断（emoji、生僻字是两个 char，不能截一半）
        var e = System.Globalization.StringInfo.GetTextElementEnumerator(one);
        var sb = new System.Text.StringBuilder();
        int k = 0;
        while (e.MoveNext() && k < MaxNameLength) { sb.Append(e.GetTextElement()); k++; }
        return sb.ToString();
    }
}
