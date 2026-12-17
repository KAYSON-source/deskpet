using System.Globalization;
using Tufty.Core;
using Tufty.Stage;
using Tufty.Stage.Interop;
using SkiaSharp;
using Tufty.UI;
using Tufty.Studio;

namespace Tufty.App;

/// Tufty 本体：从存档把桌宠放上桌面、驱动舞台、定时存属性、右键菜单。
/// 照着 Mac 版 Sources/DeskPetApp/AppDelegate.swift 的启动和保存部分翻的。
/// 托盘图标、全局快捷键、开机启动、隐藏全部（W3.3）也在这里；设置页、聊天、宠物管理在 W4–W6
sealed partial class TuftyApp : IDisposable
{
    public readonly PetStore Store;
    public AppSettings Settings;
    public readonly EventBus Bus = new();
    public readonly Win32Desktop Desk = new();
    public readonly Stage.Stage Stage;
    readonly FrameLoop loop = new();
    double lastSave, lastScreenCheck;
    /// 托盘图标、快捷键、系统通知
    public readonly TrayWindow Tray;
    /// 启动时就带着一个桌宠包（双击 .tufty 打开的）：启动好了再打开
    public string? PendingPack;
    /// 这次是怎么打开的（Program 设）。默认按开机启动算：沿用上次的隐藏状态（自测、别的入口不受影响）
    public LaunchKind Launch = LaunchKind.Login;
    /// 自测：开着时有几次「又双击了一次」叫它露面
    public int ShowRequests { get; private set; }
    /// 开机自动启动（测试副本只记在内存里）
    public readonly ILoginItem Login = PetStore.IsTestCopy ? new MemoryLoginItem() : Packaged.IsPackaged ? new StartupTaskLoginItem() : new RunKeyLoginItem();
    /// 隐藏 / 显示全部的快捷键现在用的是哪个（没开、注册不上、测试副本时是 null）
    public HotKeySpec? HideKey { get; private set; }
    /// 快捷键想开但注册不上（被别的程序占了）
    public bool HotKeyTaken { get; private set; }
    /// 屏幕可能变了（系统通知）：下一帧重新读一遍
    bool screensDirty;
    /// 一共画了几帧、现在想要的帧率（耗电自测用）
    public int Frames { get; private set; }
    public double Fps => loop.Fps;
    /// 每帧画完之后（自测用）
    public Action<double>? AfterFrame;

    /// 多久存一次属性（秒）。和 Mac 一样
    const double SaveEvery = 30;

    /// 自测时固定用的语言（Program 设）
    public static string? ForcedLanguage;

    public TuftyApp(PetStore store)
    {
        Store = store;
        Tray = new TrayWindow(TrayWindow.TitleFor(store.Root));
        Settings = store.LoadSettings();
        global::Tufty.Core.Text.Use(ForcedLanguage ?? global::Tufty.Core.Text.Resolve(Settings.Language, CultureInfo.CurrentUICulture.Name));
        Stage = new Stage.Stage(Bus, Desk)
        {
            AutoHide = Settings.AutoHide,
            PetScale = Settings.PetScale,
            Reminders = Settings.Reminders,
            TagalongSize = Settings.TagalongSize,
            WindowPlay = Settings.WindowPlay,
            QuietInFullscreen = Settings.QuietInFullscreen,
            LinkEnabled = IsEnabled,
            MenuOpener = ShowMenu,
        };
        Stage.ChatOpener = OpenChat;
        // 今天的小事（喂了几次、摸了几次、下载了几个……）：记进设置，聊天时告诉模型（和 Mac 一样，跟属性一起每 30 秒存）
        Stage.OnTally = (k, n) => { Settings.Today.Bump(k, DateTimeOffset.Now, n); tallyDirty = true; };
        PutPetsOnDesk();
        if (Settings.PetsHidden) Stage.SetConcealed(true);
        // 上次的鼠标跟班：还是它（它不在桌面上了就算了）
        if (Settings.TagalongOn && Stage.Actor(Settings.TagalongID) is { } follower) Stage.SetFollower(follower);
        SaveDesk();
        SetUpSensors();
        SetUpPomodoro();
        // 风格：启动时读设置（认不出的用默认）；以后用户换了就记住、让一只桌宠说一句
        ThemeStore.Shared.Load(Settings.ThemeID);
        ThemeStore.Shared.Changed += ThemeChanged;

        Panel = new PanelWindow(PanelModel) { OnClose = () => panelOpen = false };
        PanelModel.Perform = action => Dispatch(action, Panel.Hwnd);
        PanelModel.Displays = Displays;
        expiry.Tick += (_, _) => ClearUndo();
        PetsWin = new PetsWindow(PetsModel);
        SettingsModel.Perform = PerformSetting;
        SettingsWin = new SettingsWindow(SettingsModel);
        PetsModel.Perform = action => Dispatch(action, PetsWin.Window is { } w ? new System.Windows.Interop.WindowInteropHelper(w).Handle : 0);
        PetsModel.Displays = Displays;
        PetsModel.Portrait = PortraitOf;
        Tray.Clicked = TrayClicked;
        Tray.RightClicked = (x, y) => { Panel.Close(); ShowTrayMenu(x, y); };
        Tray.HotKeyPressed = TogglePetsHidden;
        Tray.OpenFile = path => { if (Tufty.UI.ShareRules.IsPackFile(path)) OpenPackFromOutside(path); };
        Tray.ShowRequested = () => ShowFromOutside();
        Tray.WillSleep = () => { SaveAllStats(); Stage.WillSleep(); };
        Tray.DidWake = () => { Stage.DidWake(); screensDirty = true; };
        Tray.DisplayChanged = () => screensDirty = true;
        ApplyHotKey();
        UpdateTrayIcon();
        // 旧版本开的开机启动换成带 --autostart 的写法（开关状态不变；测试副本用的是内存里的，不碰真的）
        (Login as RunKeyLoginItem)?.Upgrade();
    }

    public double Now => loop.Now;

    // MARK: 托盘面板（左键；和 Mac 菜单栏面板一样）

    public readonly PanelModel PanelModel = new() { HasPetsPage = true, HasSettingsPage = true, HasCreate = true, CanFollow = true };
    /// 「我的桌宠」
    public readonly PetsModel PetsModel = new() { HasCreate = true, HasImport = true, CanFollow = true };
    public readonly PetsWindow PetsWin;
    double lastPetsRefresh;
    public readonly PanelWindow Panel;
    bool panelOpen;
    double lastPanelRefresh;
    /// 默认团子在界面里的 id（和 Mac 一样）
    public static readonly Guid DefaultPetID = new("00000000-0000-0000-0000-00000000D0D0");
    readonly Dictionary<Guid, System.Windows.Media.ImageSource?> heads = [];

    /// 左键：开 / 关面板（刚因为点了别处收起来的，这一下就不再打开）
    public void TrayClicked(int x, int y)
    {
        if (Panel.IsShown) Panel.Close();
        else if (!Panel.JustAutoClosed) ShowPanel(x, y, focus: !PetStore.IsTestCopy);
    }

    /// focus = false：只显示，不抢焦点（数据副本上的自测用）
    public void ShowPanel(int x, int y, bool focus = true)
    {
        RefreshPanel();
        Panel.Show(x, y, focus);
        panelOpen = true;
        lastPanelRefresh = Now;
    }

    public void RefreshPanel()
    {
        PanelModel.SetPomodoro(PomodoroInfoNow());
        PanelModel.HideKeys = HideKey is { } h ? WinHotKey.Display(h).Split('+') : null;
        PanelModel.Update(PetInfos(), Stage.IsConcealed);
    }

    public void RefreshPets()
    {
        PetsModel.HideKeys = HideKey is { } h ? WinHotKey.Display(h).Split('+') : null;
        PetsModel.Update(PetInfos(), Stage.IsConcealed);
    }

    /// 打开「我的桌宠」；带 id 直接进那只的详情
    public void ShowPets(Guid? open, bool focus = true)
    {
        RefreshPets();
        PetsWin.Show(open, focus);
        lastPetsRefresh = Now;
    }

    /// 桌宠有变化：开着的面板、我的桌宠窗口都刷新
    void RefreshUI()
    {
        if (Panel.IsShown) RefreshPanel();
        if (PetsWin.IsShown) RefreshPets();
    }

    public PetActor? ActorFor(Guid id) => Stage.Actor(id == DefaultPetID ? null : id);

    /// 给界面用的桌宠列表：桌面上的在前，收起来的在后（和 Mac petInfos 一样）。
    /// 属性取整（面板上显示的就是整数），这样数字没变时面板不用重搭
    public List<PetInfo> PetInfos()
    {
        var profiles = Store.ListPets();
        var list = Stage.Actors.Select(a =>
        {
            var s = a.Stats;
            return new PetInfo(a.PetID ?? DefaultPetID, a.Name, HeadOf(a.PetID, a.Head), Math.Round(a.Hunger), Math.Round(s.Affection),
                Stage.IsConcealed ? PetStatus.Hidden : a.IsFollowing ? PetStatus.Following : a.Mode == PetMode.Sleeping ? PetStatus.Sleeping : a.IsHidden ? PetStatus.Docked : PetStatus.OnDesk)
            {
                IsDefault = a.PetID == null,
                Style = a.Style.RawValue,
                CreatedAt = profiles.FirstOrDefault(p => p.Id == a.PetID)?.CreatedAt.UtcDateTime,
                TimesPetted = s.TimesPetted, FoodsEaten = s.FoodsEaten, FilesEaten = s.FilesEaten,
                Personality = a.Personality,
                CanEditCutout = a.PetID is Guid id && Store.SourcePhotoPath(id) != null,
                Persona = a.Persona,
                Hat = a.Outfit.Hat, Glasses = a.Outfit.Glasses, Neck = a.Outfit.Neck,
                CanWearGlasses = a.PetID is Guid gid && CanWearGlasses(gid),
                PanelLocation = Stage.IsConcealed || a.IsFollowing || a.IsHidden || a.Mode == PetMode.Sleeping ? null : LocationOf(a),
            };
        }).ToList();
        foreach (var p in profiles.Where(p => Stage.Actor(p.Id) == null))
        {
            var s = (Store.LoadStats(p.Id) ?? new PetStats()).CaughtUp(DateTimeOffset.UtcNow);
            list.Add(new PetInfo(p.Id, p.Name, HeadOf(p.Id, null, p), Math.Round(s.Hunger), Math.Round(s.Affection), PetStatus.Stored)
            {
                Style = p.Style.RawValue,
                CreatedAt = p.CreatedAt.UtcDateTime,
                TimesPetted = s.TimesPetted, FoodsEaten = s.FoodsEaten, FilesEaten = s.FilesEaten,
                Personality = p.Temper,
                CanEditCutout = Store.SourcePhotoPath(p.Id) != null,
                Persona = p.Voice,
                Hat = p.Wearing.Hat, Glasses = p.Wearing.Glasses, Neck = p.Wearing.Neck,
                CanWearGlasses = p.HasFace,
            });
        }
        return list;
    }

    /// 面板第二行「在主屏右侧散步」：脚在哪块屏幕、在这块屏幕的哪一段（和 Mac refreshPanel 一样）
    string? LocationOf(PetActor a)
    {
        var screens = Desk.Screens;
        if (screens.Count == 0) return null;
        var s = Tufty.Stage.Screens.AtFeet(screens, a.Feet);
        double f = s.Frame.Width > 0 ? (a.Feet.X - s.Frame.MinX) / s.Frame.Width : 0.5;
        return PanelModel.Position(f, s.Primary, a.Mode == PetMode.Walking);
    }

    /// 默认团子的头像（画出来的，和桌面上同一个团子）：每套造型一张，最多六张，换回来不重画。照片桌宠的头像不放这里
    readonly Dictionary<string, System.Windows.Media.ImageSource?> defaultHeads = [];

    /// 头像：缩到面板用得到的大小再给界面（读一次就记住）
    System.Windows.Media.ImageSource? HeadOf(Guid? id, SKImage? head, PetProfile? p = null)
    {
        if (id is not Guid g)
        {
            var style = BodyCatalog.Known(Settings.DefaultPetStyle);
            if (!defaultHeads.TryGetValue(style.RawValue, out var dh)) defaultHeads[style.RawValue] = dh = PanelHeads.Small(PetLooks.DefaultAvatar(style), 132);
            return dh;
        }
        if (heads.TryGetValue(g, out var cached)) return cached;
        head ??= p != null ? Store.LoadAssets(p)?.Head : null;
        var img = head == null ? null : PanelHeads.Small(head, 132);
        heads[g] = img;
        return img;
    }

    /// 面板上点了什么。会让人去看桌面的（投喂、叫回来、放上桌面……）做完就收起面板；哄睡这类留着看结果（和 Mac perform 一样）
    public void Perform(PetAction action)
    {
        switch (action)
        {
            case PetAction.Feed f:
                if (ActorFor(f.Id) is not { IsConcealed: false } target) return;
                Panel.Close();
                Stage.SpawnFood(target);
                break;
            case PetAction.Chat c:
                if (ActorFor(c.Id) is { IsConcealed: false } ca)
                {
                    Panel.Close();
                    OpenChat(ca);      // 只打开输入框，不会自己发消息
                }
                break;
            case PetAction.ToggleSleep t:
                ActorFor(t.Id)?.ToggleSleep();
                break;
            case PetAction.Recall r:
                Recall(r, 0);
                break;
            case PetAction.ApplyDesk selection:
                ChangeDesk(() => Choose(selection.Ids, selection.Expected));
                break;
            case PetAction.ShowOnly only:
                ChangeDesk(() => Choose(new HashSet<Guid> { only.Id }));
                break;
            case PetAction.PauseDesk pause:
                ChangeDesk(() => SetPetsHidden(pause.Paused));
                break;
            case PetAction.UndoDesk:
                UndoDesk();
                break;
            case PetAction.PutOnDesk p:
                if (Store.Profile(p.Id) is { } prof) ChangeDesk(() => PutOnDesk(prof));
                break;
            case PetAction.PutAway p:
                if (ActorFor(p.Id) is { } a && Stage.Actors.Count > 1 && a.PetID != null) ChangeDesk(() => { TakeOff(a); SaveDesk(); });
                break;
            case PetAction.Delete d:
                Panel.Close();
                DeletePet(d.Id);
                break;
            case PetAction.ToggleConcealed:
                Panel.Close();
                ChangeDesk(TogglePetsHidden);
                break;
            case PetAction.ShowPets sp:
                Panel.Close();
                ShowPets(sp.Id, focus: !PetStore.IsTestCopy);
                break;
            case PetAction.Rename r:
                Rename(r.Id, r.Name);
                break;
            case PetAction.SetFollower sf:
                RequestFollower(sf.Id, closePanel: true);
                break;
            case PetAction.Pomodoro pc:
                Pomodoro(pc.Command);
                break;
            case PetAction.Settings:
                Panel.Close();
                ShowSettings(focus: !PetStore.IsTestCopy);
                break;
            case PetAction.NewPet:
                Panel.Close();
                ShowCreate();
                break;
            case PetAction.EditCutout ec:
                ShowEditCutout(ec.Id);
                break;
            case PetAction.SetPersonality t:
                SetPersonality(t.Id, t.Personality);
                break;
            case PetAction.SetStyle st:
                SetStyle(st.Id, st.Style);
                break;
            case PetAction.SetOutfit so:
                SetOutfit(so.Id, so.Outfit);
                break;
            case PetAction.SetPersona sp:
                SetPersona(sp.Id, sp.Persona);
                break;
            case PetAction.TryPersona tp:
                TryPersona(tp.Id);
                break;
            case PetAction.Share or PetAction.SavePack or PetAction.CopyPack or PetAction.ImportPack or PetAction.ImportFile
                or PetAction.ConfirmImport or PetAction.RevealFile:
                Panel.Close();
                PerformShare(action);
                break;
        }
        RefreshUI();
    }

    /// 改名：存档案，桌面上的那只用新名字说一句（和 Mac 一样）
    public void Rename(Guid id, string name)
    {
        if (Store.Profile(id) is not { } p || p.Name == name) return;
        p.Name = name;
        try { Store.SaveProfile(p); }
        catch (Exception e) { Alert(Text.One("app.alert.rename_failed"), e.Message); return; }
        if (Stage.Actor(id) is { } a)
        {
            a.Name = name;
            if (!Stage.IsConcealed) a.Say(Text.One("app.say.renamed", ("名字", name)));
            if (ChatPet == a && ChatWin != null) ChatWin.Model.PetName = name;
            ScheduleBooks();
        }
    }

    /// 换性格：存档案，桌面上的那只马上换、用新性格说一句示范台词（和 Mac 一样）
    public void SetPersonality(Guid id, PetPersonality t)
    {
        if (Store.Profile(id) is not { } p || p.Temper == t) return;
        p.Personality = t;
        try { Store.SaveProfile(p); }
        catch (Exception e) { Alert(Text.One("app.alert.personality_failed"), e.Message); return; }
        if (Stage.Actor(id) is { } a)
        {
            a.Personality = t;
            if (!Stage.IsConcealed) a.Say(Text.One($"personality.{Text.KeyOf(t)}.sample"));
            ScheduleBooks();
        }
    }

    /// 换造型：存档，桌面上的马上换（和 Mac setStyle 一样）。默认团子的造型存在设置里（Mac defaultPetStyle），
    /// 不写照片档案、不占宠物 ID；存不上就提示、不换（不能报成功）
    public void SetStyle(Guid id, PetStyle style)
    {
        style = BodyCatalog.Known(style);
        if (id == DefaultPetID)
        {
            if (Settings.DefaultPetStyle != style)
            {
                var old = Settings.DefaultPetStyle;
                Settings.DefaultPetStyle = style;
                try { Store.SaveSettings(Settings); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    Settings.DefaultPetStyle = old;
                    Alert(Text.One("app.alert.outfit_failed"), e.Message);
                    return;
                }
            }
        }
        else
        {
            if (Store.Profile(id) is not { } p) return;
            if (p.Style != style)
            {
                p.Style = style;
                try { Store.SaveProfile(p); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Alert(Text.One("app.alert.outfit_failed"), e.Message); return; }
            }
        }
        ActorFor(id)?.SetStyle(style);
        // 开着的聊天框、面板、我的桌宠里的头像跟着换（Mac setStyle 里刷新 chatWindow.model.head）
        if (id == DefaultPetID && ChatPet is { PetID: null } cp && ChatWin != null) ChatWin.Model.Head = HeadOf(null, cp.Head);
        RefreshUI();
    }

    /// 换装扮：存档，桌面上的马上戴上；戴上新东西说一句（和 Mac setOutfit 一样）
    public void SetOutfit(Guid id, Outfit o)
    {
        if (Store.Profile(id) is not { } p) return;
        var old = p.Wearing;
        if (old.Hat == o.Hat && old.Glasses == o.Glasses && old.Neck == o.Neck) return;
        p.Outfit = o.IsEmpty ? null : new Outfit(o.Hat, o.Glasses, o.Neck);
        try { Store.SaveProfile(p); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Alert(Text.One("app.alert.outfit_failed"), e.Message); return; }
        if (Stage.Actor(id) is { } a)
        {
            a.SetOutfit(o);
            if (!Stage.IsConcealed && !o.IsEmpty)
            {
                var lines = Text.Lines("app.say.outfit_changed");
                a.Say(lines[Random.Shared.Next(lines.Length)]);
            }
        }
    }

    /// 改人设：整理一下（去空白、截长度）再存档，桌面上的马上生效（和 Mac setPersona 一样）
    public void SetPersona(Guid id, PetPersona raw)
    {
        var persona = raw.Cleaned();
        if (Store.Profile(id) is not { } p || p.Voice.Equals(persona)) return;
        p.Persona = persona.IsEmpty ? null : persona;
        try { Store.SaveProfile(p); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Alert(Text.One("app.alert.persona_failed"), e.Message); return; }
        if (Stage.Actor(id) is { } a) a.Persona = persona;
        ScheduleBooks();
        RefreshUI();
    }

    /// 试听：桌面上的它按人设说一句（一定带上称呼或口头禅）
    public void TryPersona(Guid id)
    {
        if (Stage.Actor(id) is not { } a || Stage.IsConcealed) return;
        a.Say(PersonaFlavor.Sample(a.Persona, a.Personality), 3.5, flavored: false);
    }

    static void Alert(string title, string detail)
    {
        // 测试副本不弹窗（不抢焦点、自测不会卡在这里；Mac 审计加的），打到输出里
        if (PetStore.IsTestCopy) { Console.WriteLine($"Tufty test alert: {title}：{detail}"); return; }
        System.Windows.MessageBox.Show(detail, title, System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
    }

    /// 全隐藏时只放回目标，其他时候保留原成员。
    public void PutOnDesk(PetProfile p)
    {
        if (Stage.Actor(p.Id) != null) return;
        if (Stage.IsConcealed) Choose(new HashSet<Guid> { p.Id });
        else { Put(p, dropIn: true); SaveDesk(); }
        Stage.Actor(p.Id)?.Say(Text.One("app.say.put_on_desk", ("名字", p.Name)));
    }

    void TakeOff(PetActor a)
    {
        if (ChatPet == a) CloseChat();
        SaveStats(a);
        Stage.Remove(a);
    }

    /// 桌面上有哪几只：记进设置，下次启动还是这几只
    void SaveDesk()
    {
        ClearUndo();
        Settings.ActivePetIDs = Stage.Actors.Select(a => a.PetID).OfType<Guid>().ToList();
        // 跟班的那只被收起、删掉、团子让位了：跟班也就没了
        Settings.TagalongOn = Stage.Follower != null;
        Settings.TagalongID = Stage.Follower?.PetID;
        SaveSettings();
    }

    /// 删除一只（桌面上的、收起来的都行）：先问一句，照片和素材移到回收站（测试副本直接删）
    public void DeletePet(Guid id, bool ask = true)
    {
        if (Store.Profile(id) is not { } p) return;
        if (ask && System.Windows.MessageBox.Show(Text.One("app.delete.text"), Text.One("app.delete.title", ("名字", p.Name)),
                System.Windows.MessageBoxButton.OKCancel, System.Windows.MessageBoxImage.Question, System.Windows.MessageBoxResult.Cancel) != System.Windows.MessageBoxResult.OK)
            return;
        var a = Stage.Actor(id);
        try { Store.DeletePet(id, toRecycleBin: !PetStore.IsTestCopy); }
        catch (Exception e)
        {
            (a ?? Stage.Actors.FirstOrDefault())?.Say(Text.One("app.say.delete_failed", ("原因", e.Message)));
            return;
        }
        CancelUpgrade(id);
        ForgetImages(id);
        CancelChats(id);
        if (a != null) Stage.Remove(a);
        RefillIfEmpty();
        SaveDesk();
    }

    /// 这项联动开着吗：设置里有开关就听开关的，没有就按默认（下载、日历、打字默认关）
    public static bool IsEnabledByDefault(PetLink l) => l.DefaultOn();
    public bool IsEnabled(PetLink l) => Settings.LinkSwitches.TryGetValue(Text.KeyOf(l), out bool on) ? on : l.DefaultOn();

    // MARK: 上桌

    /// 上次桌面上的那几只；没有记录就放第一只；一只都没有就放默认的团子
    void PutPetsOnDesk()
    {
        var pets = Store.ListPets();
        var chosen = Settings.ActivePetIDs.Select(id => pets.FirstOrDefault(p => p.Id == id)).OfType<PetProfile>().ToList();
        if (chosen.Count == 0 && pets.Count > 0) chosen = [pets[0]];
        if (chosen.Count == 0) PutDefault();
        foreach (var p in chosen) Put(p);
    }

    /// 桌面空了：放剩下的第一只（说一句「换它上场」），一只都没有才放默认团子（和 Mac refillIfEmpty 一样）
    void RefillIfEmpty()
    {
        if (Stage.Actors.Count > 0) return;
        if (Store.ListPets().FirstOrDefault() is { } p)
        {
            var a = Put(p, dropIn: true);
            if (!Stage.IsConcealed) a.Say(Text.One("app.say.refill", ("名字", p.Name)));
        }
        else PutDefault();
    }

    /// 找五官专用（和抠图那个分开；后台一只一只排队做，模型不同时跑两份）
    PhotoCutter? faceCutter;
    readonly SemaphoreSlim faceGate = new(1, 1);
    /// 自测：后台还有几只在补表情图
    public int FacesPending { get; private set; }

    /// 照片还没有表情图：后台在头图和全身照上找眼睛和嘴、做出眨眼 / 张嘴的几张图，做好了换上
    /// （这期间照片被换掉了、它被收起来了就作废）。全身照的给纸片人用（Mac PetController.makeFace）
    async void MakeFaces(PetActor a, PetAssets? assets)
    {
        if (assets is not { HasFace: true, Face: null, BodyFace: null }) return;
        SKImage head = assets.Head, body = assets.Body;
        FacesPending++;
        try
        {
            await faceGate.WaitAsync();
            (FaceFrames? Face, FaceFrames? Body) made;
            try
            {
                if (!Stage.Actors.Contains(a) || a.Head != head) return;
                made = await Task.Run(() =>
                {
                    faceCutter ??= new PhotoCutter(ModelsDir);
                    return (faceCutter.Faces(head), faceCutter.Faces(body));
                });
            }
            finally { faceGate.Release(); }
            if (made.Face == null && made.Body == null) return;
            if (!Stage.Actors.Contains(a) || a.Head != head || a.BodyImage != body) return;
            a.SetLook(head, a.Shirt, a.Skin, body, made.Face, made.Body);
            PetsModel.Redraw();         // 详情页的全身照能戴上眼镜了
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // 找不到模型、模型出错：就不眨眼，别的照常
            Console.Error.WriteLine($"Tufty: 表情图没做出来（{a.Name}）：{e.Message}");
        }
        finally { FacesPending--; }
    }

    /// 放默认团子：穿上次选的造型（存坏了、认不出的按卫衣）
    internal void PutDefault() => Stage.Add(null, Text.One("app.default_pet.name"), null, BodyCatalog.Known(Settings.DefaultPetStyle));

    PetActor Put(PetProfile p, bool dropIn = false)
    {
        var assets = Store.LoadAssets(p);
        var a = Stage.Add(p.Id, p.Name, assets?.Head, p.Style, dropIn, assets?.Shirt, assets?.Skin, assets?.Body, assets?.Face, assets?.BodyFace);
        a.Personality = p.Temper;
        a.Persona = p.Voice;
        a.SetOutfit(p.Wearing);
        // 读回属性，补算不在桌面上的这段时间
        a.Stats = (Store.LoadStats(p.Id) ?? new PetStats()).CaughtUp(DateTimeOffset.UtcNow);
        ApplyBook(a, DateTimeOffset.Now);
        ScheduleBooks();
        MakeFaces(a, assets);
        QueueUpgrade(p);
        return a;
    }

    // MARK: 保存

    void SaveStats(PetActor a)
    {
        if (a.PetID is not Guid id) return;
        var s = a.Stats;
        // 隐藏着的时候属性是冻住的：按离线补算到现在再存，下次启动接着算
        if (a.IsConcealed) s = s.CaughtUp(DateTimeOffset.UtcNow); else s.UpdatedAt = DateTimeOffset.UtcNow;
        try { Store.SaveStats(id, s); }
        catch (Exception e) { LogDiag($"保存属性失败：{e.GetType().Name}"); }
    }

    bool tallyDirty;
    public void SaveAllStats()
    {
        foreach (var a in Stage.Actors) SaveStats(a);
        if (tallyDirty) { tallyDirty = false; SaveSettings(); }
    }

    public void SaveSettings()
    {
        try { Store.SaveSettings(Settings); }
        catch (Exception e) { LogDiag($"保存设置失败：{e.GetType().Name}"); }
    }

    /// 设置页「在窗口上玩」
    public void SetWindowPlay(bool on)
    {
        Settings.WindowPlay = on;
        Stage.WindowPlay = on;
        SaveSettings();
    }

    /// 让桌宠演示一下：不管开关、不管冷却，马上派一只（或大家）去；状态类的过几秒自己收尾
    public void DemoLink(PetLink l)
    {
        if (Stage.IsConcealed) return;
        Stage.Preview(l);
    }

    // MARK: 隐藏全部（托盘、快捷键）

    public void TogglePetsHidden() => SetPetsHidden(!Stage.IsConcealed);

    /// 隐藏全部：桌面上一只都不露，只剩托盘图标（变淡）；记进设置，开机启动时也藏着。
    /// 叫出来时先看一眼屏幕：藏着的时候拔掉的副屏、改过的分辨率，桌宠不能留在看不见的地方。say = 叫出来后说一句
    public void SetPetsHidden(bool on, bool say = true)
    {
        if (on == Stage.IsConcealed) return;
        ClearUndo();
        if (on) SaveAllStats();
        Stage.SetConcealed(on);
        Settings.PetsHidden = on;
        SaveSettings();
        if (!on)
        {
            Desk.RefreshScreens();
            Stage.ScreensChanged();
        }
        UpdateTrayIcon();
        if (!on && say && Stage.Actors.Count > 0)
        {
            var lines = Text.Lines("app.say.revealed");
            Stage.Actors[Random.Shared.Next(Stage.Actors.Count)].Say(lines[Random.Shared.Next(lines.Length)]);
        }
    }

    /// 按设置注册快捷键。测试副本不注册（和 Mac 一样：免得和你平时用的那个抢）
    public void ApplyHotKey()
    {
        HideKey = null;
        HotKeyTaken = false;
        if (!Settings.HideHotKeyOn || PetStore.IsTestCopy || hotKeyPaused) { Tray.SetHotKey(null); return; }
        var spec = WinHotKey.Effective(Settings.HideHotKey);
        int err = Tray.SetHotKey(spec);
        if (err == 0) HideKey = spec;
        else HotKeyTaken = true;
    }

    public void UpdateTrayIcon()
    {
        string? k = HideKey is { } h ? WinHotKey.Display(h) : null;
        string tip = Stage.IsConcealed
            ? k != null ? Text.One("menu.status.tooltip.hidden.key", ("快捷键", k)) : Text.One("menu.status.tooltip.hidden")
            : k != null ? Text.One("menu.status.tooltip.key", ("快捷键", k)) : "Tufty";
        // 番茄钟在走：Mac 在菜单栏图标旁边写剩余时间；Windows 托盘图标旁边放不了字，写在鼠标悬停的提示里
        if (PomodoroInfoNow() is { Phase: not Core.Pomodoro.Phase.Idle } pi) tip = $"{tip}\n🍅 {pi.Summary}";
        if (Tray.Displays(Stage.IsConcealed, tip)) return;
        Tray.Show(Stage.IsConcealed, tip);
    }


    // MARK: 托盘菜单（Mac 菜单栏右键的「完整菜单」里 W3 用得到的几项；左键的面板在 W5）

    public enum Cmd { Show = 1, Hide, Feed, UndockAll, DockAll, RecallAll, AutoHide, WindowPlay, Login, Quit, Settings, MyPets, NewPet, Onboarding, About, ExportDiagnostics }
    /// 「桌面上的桌宠」子菜单：OnDeskBase + 第几只（按「我的桌宠」的顺序）
    public const int OnDeskBase = 3000;
    public const int LinkBase = 2000;

    void ChangeLogin(bool on)
    {
        var before = Login.State;
        bool success = (before is LoginState.On or LoginState.Off) && Login.Set(on);
        var actual = Login.State;
        if (!success || actual.Enabled() != on)
        {
            string detail = actual is LoginState.On or LoginState.Off ? Text.One("win.login.failed") : actual.Detail();
            Alert(Text.One("settings.general.login.title"), detail);
        }
        RefreshSettings();
    }

    TrayItem LinkMenu()
    {
        var ready = ReadyLinks;
        return new TrayItem(0, Text.One("settings.links.title"))
        {
            Sub = Enum.GetValues<PetLink>().Where(l => !Links.Unavailable.Contains(l))
                .Select(l => new TrayItem(LinkBase + (int)l, l.Name(), IsEnabled(l), ready.Contains(l))).ToList()
        };
    }
    List<Guid> menuPets = [];

    /// 菜单最上面那行：名字 · 饱食度 · 亲密度 · 心情（灰的，只看）
    TrayItem InfoItem(PetActor a)
    {
        string mood = a.IsConcealed ? Text.One("menu.info.mood.hidden") : a.IsFollowing ? Text.One("menu.info.mood.following") : a.IsHidden ? Text.One("menu.info.mood.docked")
            : a.Mode == PetMode.Sleeping ? Text.One("menu.info.mood.sleeping") : a.Hunger < 25 ? Text.One("menu.info.mood.hungry") : Text.One("menu.info.mood.happy");
        string love = a.PetID == null ? "" : Text.One("menu.info.affection", ("亲密度", $"{(int)a.Stats.Affection}"));
        return new(0, Text.One("menu.info.line", ("名字", a.Name), ("饱食度", $"{(int)a.Hunger}"), ("亲密度", love), ("心情", mood)), Enabled: false);
    }

    /// 托盘菜单现在长什么样（自测直接看这个，不真的弹菜单）
    public List<TrayItem> TrayMenu()
    {
        var items = new List<TrayItem>();
        bool many = Stage.Actors.Count > 1, hidden = Stage.IsConcealed, shown = !hidden;
        foreach (var a in Stage.Actors) items.Add(InfoItem(a));
        items.Add(TrayItem.Separator);
        items.AddRange(HideItems());
        items.Add(TrayItem.Separator);
        items.Add(new((int)Cmd.MyPets, Text.One("menu.status.my_pets")));
        items.Add(new((int)Cmd.NewPet, Text.One("menu.common.new_pet")));
        var pets = Store.ListPets();
        menuPets = pets.Select(p => p.Id).ToList();
        if (pets.Count > 0)
            items.Add(new(0, Text.One("menu.status.on_desk"))
            {
                Sub = pets.Select((p, i) =>
                {
                    bool on = Stage.Actor(p.Id) != null;
                    return new TrayItem(OnDeskBase + i, p.Name, on, !(on && Stage.Actors.Count == 1));   // 至少留一只在桌面上
                }).ToList(),
            });
        items.Add(FollowerMenu());
        items.Add(TrayItem.Separator);
        items.Add(new((int)Cmd.Feed, Text.One("menu.common.feed"), Enabled: shown));
        // 出来玩 / 躲到边上：两项都在，全部一样时打勾
        int docked = Stage.Actors.Count(a => a.IsHidden);
        items.Add(new((int)Cmd.UndockAll, Text.One(many ? "menu.status.undock_all" : "menu.common.undock"), docked == 0, shown));
        items.Add(new((int)Cmd.DockAll, Text.One(many ? "menu.status.dock_all" : "menu.common.dock"), docked == Stage.Actors.Count && docked > 0, shown));
        items.Add(new((int)Cmd.RecallAll, Text.One(many ? "menu.status.recall_all" : "menu.common.recall"), Enabled: shown));
        if (hidden) items.Add(new(0, Text.One("menu.status.hidden_note"), Enabled: false));
        items.Add(TrayItem.Separator);
        items.Add(new((int)Cmd.AutoHide, Text.One("menu.status.auto_hide"), Stage.AutoHide));
        items.Add(new((int)Cmd.WindowPlay, Text.One("menu.status.window_play"), Stage.WindowPlay));
        items.Add(new((int)Cmd.Login, Text.One("menu.status.login_item"), Login.IsOn));
        items.Add(TrayItem.Separator);
        if (PomodoroMenuItem() is { } pomo) items.Add(pomo);
        items.Add(LinkMenu());
        items.Add(ThemeMenu());
        items.Add(new((int)Cmd.Onboarding, Text.One("menu.status.onboarding")));
        items.Add(new((int)Cmd.About, Text.One("menu.status.about")));
        items.Add(new((int)Cmd.ExportDiagnostics, Text.One("menu.status.export_diagnostics")));
        items.Add(TrayItem.Separator);
        items.Add(new((int)Cmd.Settings, Text.One("menu.common.settings")));
        items.Add(new((int)Cmd.Quit, Text.One("menu.status.quit")));
        return items;
    }

    /// 「鼠标跟班」子菜单：FollowerBase = 不要跟班，FollowerBase + 1 + 第几只（桌面上的顺序）；TagSizeBase + 第几档
    public const int FollowerBase = 4100, TagSizeBase = 4200;

    /// 托盘的「鼠标跟班」子菜单：不要跟班 / 桌面上的每一只（现在是谁就打勾），再加大小三档
    public TrayItem FollowerMenu()
    {
        var sub = new List<TrayItem> { new(FollowerBase, Text.One("menu.status.follower.none"), Stage.Follower == null) { Radio = true }, TrayItem.Separator };
        sub.AddRange(Stage.Actors.Select((a, i) => new TrayItem(i < TagSizeBase - FollowerBase - 1 ? FollowerBase + 1 + i : 10000 + i, a.Name, a == Stage.Follower) { Radio = true, FollowerId = Identity(a) }));
        sub.Add(TrayItem.Separator);
        sub.Add(new(0, Text.One("menu.status.follower.size"), Enabled: false));
        sub.AddRange(Enum.GetValues<TagalongSize>().Select((s, i) => new TrayItem(TagSizeBase + i,
            s == TagalongSize.Medium ? Text.One("menu.status.follower.size.medium", ("大小", s.Title())) : s.Title(), Settings.TagalongSize == s) { Radio = true }));
        return new(0, Text.One("menu.status.follower.title", ("名字", Stage.Follower?.Name ?? Text.One("menu.status.follower.title.none")))) { Sub = sub };
    }

    /// 明确传入 null 才解除跟班。全隐藏时只唤出选中的那只。
    void RequestFollower(Guid? id, bool closePanel = false)
    {
        var actor = id is Guid key ? ActorFor(key) : null;
        if (actor == Stage.Follower || (id != null && actor == null)) return; // 过期的非空目标不是解除跟班
        if (closePanel) Panel.Close();
        SetFollower(actor);
    }

    public void SetFollower(PetActor? a)
    {
        if (a == Stage.Follower || (a != null && !Stage.Actors.Contains(a))) return;
        if (a != null && Stage.IsConcealed)
        {
            // 在解除隐藏之前一次换好名单和跟班，避免中间状态覆盖撤销快照。
            var id = Identity(a);
            ChangeDesk(() => ApplyDesk(new(new HashSet<Guid> { id }, id, false)));
            if (Stage.IsConcealed) return;
        }
        else
        {
            Stage.SetFollower(a);
            SaveDesk();
        }
        if (a != null)
        {
            var lines = Text.Lines("app.say.follow.start");
            a.SayImportant(lines[Random.Shared.Next(lines.Length)], 3.5, flavored: true);
        }
        RefreshUI();
    }

    public void SetTagalongSize(TagalongSize s)
    {
        if (s == Settings.TagalongSize) return;
        Settings.TagalongSize = s;
        Stage.TagalongSize = s;
        SaveSettings();
        RefreshUI();
    }

    /// 菜单里风格那几项的编号：ThemeBase + 在 DPTheme.All 里的位置
    public const int ThemeBase = 100;

    /// 「风格」子菜单（和 Mac 菜单栏的一样）：5 种按顺序，默认的标着（默认），每种一个强调色小圆点，现在用的打勾
    public static TrayItem ThemeMenu() => new(0, ThemeStore.MenuTitle)
    {
        Sub = DPTheme.All.Select((t, i) => new TrayItem(ThemeBase + i, ThemeStore.MenuName(t), t.Id == ThemeStore.Shared.Theme.Id)
        {
            Swatch = t.Accent.Light,
            Radio = true,
        }).ToList(),
    };

    /// 换了风格：记住，让一只看得见的桌宠用一句话告诉你（气泡换样子在 W2.5）
    void ThemeChanged(DPTheme t)
    {
        Settings.ThemeID = t.Id;
        SaveSettings();
        RefreshSettings();
        if (!Stage.IsConcealed && (Stage.Actors.FirstOrDefault(a => !a.IsHidden) ?? Stage.Actors.FirstOrDefault()) is { } a)
            a.Say(Text.One("app.say.theme_changed", ("风格", t.Name)));
    }

    /// 显示 / 隐藏全部：两项都在，现在是哪个就打勾（点打勾的那项什么都不做）
    List<TrayItem> HideItems()
    {
        bool many = Stage.Actors.Count > 1, hidden = Stage.IsConcealed;
        string k = HideKey is { } h ? "\t" + WinHotKey.Display(h) : "";
        return
        [
            new((int)Cmd.Show, Text.One(many ? "menu.hide.show_all" : "menu.hide.show_one") + (hidden ? k : ""), !hidden),
            new((int)Cmd.Hide, Text.One(many ? "menu.hide.hide_all" : "menu.hide.hide_one") + (hidden ? "" : k), hidden),
        ];
    }

    void ShowTrayMenu(int x, int y)
    {
        var menu = TrayMenu();
        RunTray(menu, (Cmd)Tray.ShowMenu(menu, x, y));
    }

    // TrackPopupMenu 期间可能派发其他消息。只解析本次弹出的菜单，不再用当前名单下标。
    public void RunTray(IReadOnlyList<TrayItem> menu, Cmd command)
    {
        var item = menu.SelectMany(i => i.Sub ?? []).FirstOrDefault(i => i.Id == (int)command && i.FollowerId != null);
        if (item?.FollowerId is Guid id) RequestFollower(id);
        else Run(command);
    }

    /// 执行菜单里的一项（托盘菜单和自测都走这里）
    public void Run(Cmd c)
    {
        switch (c)
        {
            case Cmd.Show: SetPetsHidden(false); break;
            case Cmd.Hide: SetPetsHidden(true); break;
            case Cmd.Feed: Stage.SpawnFood(); break;
            case Cmd.UndockAll: Stage.SetAllDocked(false); break;
            case Cmd.DockAll: Stage.SetAllDocked(true); break;
            case Cmd.RecallAll: Stage.RecallAll(); break;
            case Cmd.AutoHide: SetAutoHide(!Stage.AutoHide); break;
            case Cmd.WindowPlay:
                SetWindowPlay(!Stage.WindowPlay);
                if (!Stage.IsConcealed && Stage.Actors.FirstOrDefault(a => !a.IsHidden) is { } p)
                    p.Say(Text.One(Stage.WindowPlay ? "app.say.window_play.on" : "app.say.window_play.off"));
                break;
            case Cmd.Login: ChangeLogin(!Login.IsOn); break;
            case Cmd.Quit: Quit(); break;
            case Cmd.Settings: ShowSettings(focus: !PetStore.IsTestCopy); break;
            case Cmd.MyPets: ShowPets(null, focus: !PetStore.IsTestCopy); break;
            case Cmd.NewPet: ShowCreate(); break;
            case Cmd.Onboarding: ShowOnboarding(); break;
            case Cmd.About: ShowAbout(); break;
            case Cmd.ExportDiagnostics: ExportDiagnostics(); break;
            case >= (Cmd)PomodoroBase and < (Cmd)(PomodoroBase + 5): Pomodoro((PomodoroCommand)((int)c - PomodoroBase)); break;
            case (Cmd)FollowerBase: SetFollower(null); break;
            case >= (Cmd)TagSizeBase and < (Cmd)(TagSizeBase + 3): SetTagalongSize((TagalongSize)((int)c - TagSizeBase)); break;
            case >= (Cmd)LinkBase and < (Cmd)OnDeskBase:
                var link = (PetLink)((int)c - LinkBase);
                if (ReadyLinks.Contains(link) && !Links.Unavailable.Contains(link))
                {
                    SetLink(Text.KeyOf(link), !IsEnabled(link));
                    RefreshSettings();
                }
                break;
            case >= (Cmd)OnDeskBase when (int)c - OnDeskBase < menuPets.Count:
                ToggleOnDesk(menuPets[(int)c - OnDeskBase]);
                break;
            case >= (Cmd)ThemeBase when (int)c - ThemeBase < DPTheme.All.Count:
                ThemeStore.Shared.Select(DPTheme.All[(int)c - ThemeBase].Id);
                break;
        }
    }

    /// 「桌面上的桌宠」里点一只：在桌面上就收起（至少留一只），不在就放上去
    public void ToggleOnDesk(Guid id)
    {
        Perform(Stage.Actor(id) != null ? new PetAction.PutAway(id) : new PetAction.PutOnDesk(id));
    }

    public void SetAutoHide(bool on)
    {
        if (on == Stage.AutoHide) return;
        Stage.AutoHide = on;
        Settings.AutoHide = on;
        SaveSettings();
        foreach (var a in Stage.Actors) a.NoteInteraction();
        Stage.Actors.FirstOrDefault()?.Say(Text.One(on ? "app.say.auto_hide.on" : "app.say.auto_hide.off"));
    }

    // MARK: 运行

    public void Run()
    {
        lastSave = lastScreenCheck = loop.Now;
        // 自己双击打开的，上次全藏起来了：先叫出来（没有主窗口，不然像是打不开）。开机启动的照旧藏着
        // 第一次打开时有新手介绍，只叫出来不弹面板；以后的和 Mac restoreFromAppIcon 一样：叫出来再弹面板
        if (LaunchRules.RevealAtLaunch(Launch, Settings.PetsHidden))
        {
            if (Settings.Onboarded) ShowFromOutside(launch: true);
            else SetPetsHidden(false, say: false);
        }
        Greet();
        CheckDiagnosticsAtLaunch();
        loop.Run(now =>
        {
            // 屏幕布局：系统说变了就马上读；另外每 5 秒看一次兜底（有的变化系统不发通知）
            if (screensDirty || now - lastScreenCheck >= 5)
            {
                screensDirty = false;
                lastScreenCheck = now;
                if (Desk.RefreshScreens()) Stage.ScreensChanged();
            }
            loop.Fps = Stage.Step(now);
            Sensors.Tick(now);
            Links.Tick(now);
            if (now - lastNameCheck >= 5) { lastNameCheck = now; RememberCalendarNames(); }
            if (now - lastPomodoroTick >= 1) { lastPomodoroTick = now; Tray.RetryRegistration(); PomodoroTick(); }
            // 面板开着：每半秒刷新一次（属性条、睡没睡、躲没躲）
            if (panelOpen && now - lastPanelRefresh >= 0.5) { lastPanelRefresh = now; RefreshPanel(); }
            // 我的桌宠开着：每秒刷新一次
            if (PetsWin.IsShown && now - lastPetsRefresh >= 1) { lastPetsRefresh = now; RefreshPets(); }
            if (SettingsWin.IsShown && now - lastSettingsRefresh >= 1) { lastSettingsRefresh = now; RefreshSettings(); }
            // 聊天框跟着桌宠走
            if (ChatWin != null) ChatTick(now);
            BooksTick(now);
            Frames++;
            if (now - lastSave >= SaveEvery) { lastSave = now; SaveAllStats(); }
            AfterFrame?.Invoke(now);
        });
        SaveAllStats();
        LogDiag("退出");
    }

    public void Quit() => loop.Stop();

    // MARK: 右键菜单（最基本的几项；完整的菜单在 W4–W6 随功能一起加）

    const uint MF_CHECKED = 0x8, MF_SEPARATOR = 0x800;

    /// 右键某一只的菜单（和 Mac petMenu 一样）
    public enum PetCmd { Chat = 499, Only = 498, Detail = 500, EditCutout, Feed, Awake, Sleep, Undock, Dock, Recall, PutAway, Delete, NewPet, Follow, FollowBack, Share,
        PersonalityBase = 600, StyleBase = 620, HatBase = 640, GlassesBase = 660, NeckBase = 680, TakeOffAll = 699 }

    public List<TrayItem> PetMenu(PetActor a)
    {
        bool sleeping = a.Mode == PetMode.Sleeping;
        var items = new List<TrayItem>
        {
            InfoItem(a),
            new((int)PetCmd.Chat, Text.One("menu.pet.chat")),
            new((int)PetCmd.Detail, Text.One("menu.pet.detail")),
            TrayItem.Separator,
            new(0, Text.One("menu.pet.style", ("造型", BodyCatalog.Name(a.Style))))
            {
                Sub = BodyCatalog.All.Select((t, i) => new TrayItem((int)PetCmd.StyleBase + i, t.Name, t.Id == BodyCatalog.Known(a.Style)) { Radio = true }).ToList(),
            },
        };
        if (a.PetID is Guid id)
        {
            items.Add(new(0, Text.One("menu.pet.personality", ("性格", PetPersonalityInfo.Title(a.Personality))))
            {
                Sub = Enum.GetValues<PetPersonality>().Select(t => new TrayItem((int)PetCmd.PersonalityBase + (int)t, PetPersonalityInfo.Title(t), t == a.Personality) { Radio = true }).ToList(),
            });
            items.Add(OutfitMenu(a.Outfit, CanWearGlasses(id)));
            if (Store.SourcePhotoPath(id) != null) items.Add(new((int)PetCmd.EditCutout, Text.One("menu.pet.edit_cutout")));
            items.Add(TrayItem.Separator);
        }
        if (PomodoroMenuItem() is { } pomo) items.AddRange([pomo, TrayItem.Separator]);
        items.Add(new((int)PetCmd.Feed, Text.One("menu.common.feed")));
        items.Add(new((int)PetCmd.Awake, Text.One("menu.pet.awake"), !sleeping) { Radio = true });
        items.Add(new((int)PetCmd.Sleep, Text.One("menu.pet.sleep"), sleeping) { Radio = true });
        items.Add(new((int)PetCmd.Undock, Text.One("menu.common.undock"), !a.IsHidden) { Radio = true });
        items.Add(new((int)PetCmd.Dock, Text.One("menu.common.dock"), a.IsHidden) { Radio = true });
        items.Add(new((int)PetCmd.Recall, Text.One("menu.common.recall")));
        items.Add(TrayItem.Separator);
        // 跟班自己点不到（右键菜单只会出现在桌面上的这些身上），所以这里顺便能让现在的跟班回来
        items.Add(new((int)PetCmd.Follow, Text.One("menu.pet.follow")));
        if (Stage.Follower is { } f) items.Add(new((int)PetCmd.FollowBack, Text.One("menu.pet.follow.back", ("名字", f.Name))));
        items.Add(TrayItem.Separator);
        items.AddRange(HideItems());
        if (a.PetID != null)
        {
            items.Add(TrayItem.Separator);
            items.Add(new((int)PetCmd.Share, Text.One("menu.pet.share")));
            items.Add(new((int)PetCmd.Only, Text.One("panel.visibility.only"), Enabled: Stage.Actors.Count > 1));
            items.Add(new((int)PetCmd.PutAway, Text.One("menu.pet.put_away") +
                (Stage.Actors.Count > 1 ? "" : " · " + Text.One("pets.card.putAway.lastOne")), Enabled: Stage.Actors.Count > 1));
            items.Add(new((int)PetCmd.Delete, Text.One("menu.pet.delete", ("名字", a.Name))));
        }
        items.Add(TrayItem.Separator);
        items.Add(new((int)PetCmd.NewPet, Text.One("menu.common.new_pet")));
        return items;
    }

    /// 「装扮」子菜单：帽子 / 眼镜 / 脖子上的各一层，第一项是「不戴」（和 Mac outfitMenu 一样）
    static TrayItem OutfitMenu(Outfit o, bool glasses)
    {
        static List<TrayItem> Slot<T>(int baseId, T? cur, Func<T, string> name) where T : struct, Enum
        {
            var list = new List<TrayItem> { new(baseId, Text.One("menu.outfit.none"), cur == null) { Radio = true } };
            var all = Enum.GetValues<T>();
            for (int i = 0; i < all.Length; i++)
                list.Add(new(baseId + 1 + i, name(all[i]), cur is { } c && c.Equals(all[i])) { Radio = true });
            return list;
        }
        string Title(string part, string? now) => Text.One("menu.outfit.slot", ("部位", part), ("装扮", now ?? Text.One("menu.outfit.none")));
        var sub = new List<TrayItem>
        {
            new(0, Title(Text.One("menu.outfit.hat"), o.Hat?.Name())) { Sub = Slot((int)PetCmd.HatBase, o.Hat, k => k.Name()) },
            new(0, Title(Text.One("menu.outfit.glasses"), o.Glasses?.Name()), Enabled: glasses) { Sub = Slot((int)PetCmd.GlassesBase, o.Glasses, k => k.Name()) },
            new(0, Title(Text.One("menu.outfit.neck"), o.Neck?.Name())) { Sub = Slot((int)PetCmd.NeckBase, o.Neck, k => k.Name()) },
        };
        if (!o.IsEmpty) sub.AddRange([TrayItem.Separator, new((int)PetCmd.TakeOffAll, Text.One("menu.outfit.take_off_all"))]);
        return new(0, Text.One("menu.outfit.title", ("装扮", o.Summary))) { Sub = sub };
    }

    /// 装扮子菜单的一项换成整套装扮（不是装扮的项返回 null）
    static Outfit? OutfitFor(Outfit o, int cmd)
    {
        static T? Kind<T>(int i) where T : struct, Enum => i == 0 ? null : Enum.GetValues<T>()[i - 1];
        return cmd switch
        {
            >= (int)PetCmd.HatBase and < (int)PetCmd.GlassesBase when cmd - (int)PetCmd.HatBase <= Enum.GetValues<HatKind>().Length
                => new Outfit(Kind<HatKind>(cmd - (int)PetCmd.HatBase), o.Glasses, o.Neck),
            >= (int)PetCmd.GlassesBase and < (int)PetCmd.NeckBase when cmd - (int)PetCmd.GlassesBase <= Enum.GetValues<GlassesKind>().Length
                => new Outfit(o.Hat, Kind<GlassesKind>(cmd - (int)PetCmd.GlassesBase), o.Neck),
            >= (int)PetCmd.NeckBase and < (int)PetCmd.TakeOffAll when cmd - (int)PetCmd.NeckBase <= Enum.GetValues<NeckKind>().Length
                => new Outfit(o.Hat, o.Glasses, Kind<NeckKind>(cmd - (int)PetCmd.NeckBase)),
            (int)PetCmd.TakeOffAll => new Outfit(),
            _ => null,
        };
    }

    /// 执行右键菜单里的一项（菜单和自测都走这里）
    public void RunPet(PetActor a, int cmd)
    {
        if (cmd is >= PomodoroBase and < PomodoroBase + 5) { Pomodoro((PomodoroCommand)(cmd - PomodoroBase)); return; }
        bool sleeping = a.Mode == PetMode.Sleeping;
        Guid id = a.PetID ?? DefaultPetID;
        switch (cmd)
        {
            case (int)PetCmd.Chat: OpenChat(a); break;
            case (int)PetCmd.Detail: ShowPets(id, focus: !PetStore.IsTestCopy); break;
            case (int)PetCmd.EditCutout: ShowEditCutout(id); break;
            case (int)PetCmd.Share: Perform(new PetAction.Share(id)); break;
            case (int)PetCmd.Feed: Stage.SpawnFood(a); break;
            case (int)PetCmd.Awake when sleeping: a.ToggleSleep(); break;
            case (int)PetCmd.Sleep when !sleeping: a.ToggleSleep(); break;
            case (int)PetCmd.Undock when a.IsHidden: a.ToggleHide(); break;
            case (int)PetCmd.Dock when !a.IsHidden: a.ToggleHide(); break;
            case (int)PetCmd.Recall:
                Recall(new PetAction.Recall(id), Desk.Screens.Count == 0 ? 0 : Screens.AtFeet(Desk.Screens, a.Feet).Handle);
                break;
            case (int)PetCmd.Only: Perform(new PetAction.ShowOnly(id)); break;
            case (int)PetCmd.PutAway: Perform(new PetAction.PutAway(id)); break;
            case (int)PetCmd.Delete: DeletePet(id); break;
            case (int)PetCmd.NewPet: ShowCreate(); break;
            case (int)PetCmd.Follow: SetFollower(a); break;
            case (int)PetCmd.FollowBack: SetFollower(null); break;
            case (int)Cmd.Show or (int)Cmd.Hide: Run((Cmd)cmd); break;
            case >= (int)PetCmd.StyleBase and < (int)PetCmd.HatBase when cmd - (int)PetCmd.StyleBase < BodyCatalog.All.Length:
                SetStyle(id, BodyCatalog.All[cmd - (int)PetCmd.StyleBase].Id);
                break;
            case >= (int)PetCmd.HatBase and <= (int)PetCmd.TakeOffAll when OutfitFor(a.Outfit, cmd) is { } outfit:
                SetOutfit(id, outfit);
                break;
            case >= (int)PetCmd.PersonalityBase and < (int)PetCmd.StyleBase when cmd - (int)PetCmd.PersonalityBase < Enum.GetValues<PetPersonality>().Length:
                if (a.PetID is Guid pid) SetPersonality(pid, (PetPersonality)(cmd - (int)PetCmd.PersonalityBase));
                break;
        }
        RefreshUI();
    }

    void ShowMenu(PetActor a, Vec at) => RunPet(a, Tray.ShowMenu(PetMenu(a), -1, -1, below: true));

    // MARK: 新建 / 重新修图（和 Mac showCreate / showEditCutout / createPet / saveCutout 一样）

    /// 开着的向导（同时只开一个）
    public CreateWindow? CreateWin { get; private set; }
    PhotoCutter? cutter;
    /// 抠图模型：装好的程序在 exe 旁边的 models；开发时在 文档\Tufty-models
    public static string ModelsDir
    {
        get
        {
            string beside = Path.Combine(AppContext.BaseDirectory, "models");
            return Directory.Exists(beside) ? beside
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Tufty-models");
        }
    }

    /// 打开新建向导（已经开着就拿到前面；带照片就直接开始抠）
    public void ShowCreate(string? photo = null)
    {
        if (CreateWin is { IsShown: true } w)
        {
            w.Show(focus: !PetStore.IsTestCopy);
            if (photo != null && !w.Model.IsEditing && w.Model.Editor == null) w.Model.Load(photo);
            return;
        }
        var m = new CreateModel(path => Analyze(path, new CutoutEdits()),
                                defaultName: PetStore.NextDefaultName(Store.ListPets().Select(p => p.Name).ToList()), withOutfit: true)
        {
            Portrait = WizardPortrait,
        };
        m.OnCreate = CreatePet;
        OpenCreate(m);
        if (photo != null) m.Load(photo);
    }

    /// 重新修图（本机要留着原图）。已经开着一个向导就只把它拿到前面，免得丢掉那边的修改
    public void ShowEditCutout(Guid id)
    {
        if (Store.Profile(id) is not { } p || Store.SourcePhotoPath(id) is not { } src) return;
        if (CreateWin is { IsShown: true } w) { w.Show(focus: !PetStore.IsTestCopy); return; }
        CancelUpgrade(id);
        var edits = Store.LoadEdits(id);
        var m = new CreateModel(path => Analyze(path, edits), edit: (id, p.Name)) { Style = p.Style, Portrait = WizardPortrait };
        m.OnSave = SaveCutout;
        OpenCreate(m);
        m.Load(src);
    }

    void OpenCreate(CreateModel m)
    {
        var w = new CreateWindow(m);
        w.OnClosed = () => { if (CreateWin == w) CreateWin = null; };
        CreateWin = w;
        w.Show(focus: !PetStore.IsTestCopy);
    }

    /// 在后台读图、找人找脸，回到主线程做成编辑器。能直接告诉用户的错误（没找到人、读不了图）原样显示
    async Task<ICutoutEditing> Analyze(string path, CutoutEdits edits)
    {
        cutter ??= new PhotoCutter(ModelsDir);
        var c = cutter;
        CutoutDraft draft;
        try { draft = await Task.Run(() => c.Analyze(path)); }
        catch (MattingException e) { throw new MessageException(e.Message); }
        return new StudioEditor(new CutoutEditor(draft, edits));
    }

    /// 向导走完：存档、放上桌面（团子让位，新的从屏幕上方掉下来、打个招呼）
    void CreatePet(NewPet n)
    {
        PetProfile p;
        try
        {
            p = Store.CreatePet(n.Name, n.Style, n.Assets, PhotoCutter.Version, n.Photo, n.Personality, n.Edits);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            CreateWin?.Model.Failed(Text.One("app.create.save_failed", ("原因", e.Message)));
            return;
        }
        CreateWin?.Close();
        var a = Welcome(p);
        a.Celebrate();
        a.Say(n.Personality == PetPersonality.Easygoing ? Text.One("app.say.created") : n.Personality.Sample(), 3.5);
        if (PetsWin.IsShown) PetsModel.Open(p.Id);
        RefreshUI();
    }

    /// 修图保存：换素材、记下修改，桌面上那只马上换
    void SaveCutout(Guid id, CutoutEdits edits, PetAssets assets)
    {
        try
        {
            // 素材和修图记录一起换：要么都换上，要么都不变（Mac 审计加的）
            CancelUpgrade(id);
            var version = Math.Max(Store.Profile(id)?.Algo ?? 0, PhotoCutter.Version);
            Store.UpdateAssets(id, assets, version, edits);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            CreateWin?.Model.Failed(Text.One("app.create.save_failed", ("原因", e.Message)));
            return;
        }
        CreateWin?.Close();
        ForgetImages(id);
        if (Stage.Actor(id) is { } a)
        {
            a.SetLook(assets.Head, assets.Shirt, assets.Skin, assets.Body, assets.Face, assets.BodyFace);
            MakeFaces(a, assets);       // 新的头图还没有表情图：后台补上
            if (!Stage.IsConcealed) a.Say(Text.One("app.say.cutout_saved"));
        }
        RefreshUI();
    }

    // MARK: 感官（和 Mac setUpLinks / SensorHub 一样：按设置开关，每帧 Tick）

    public SensorHub Sensors { get; private set; } = null!;
    public LinkHub Links { get; private set; } = null!;

    /// 「下载」「屏幕截图」看哪个文件夹：你自己的；数据副本（自测、调试）绝不碰真的，用副本里的假文件夹
    string WatchedFolder(Guid known, string fakeName, string fallback, string envName)
    {
        // 和 Mac 一样（Mac 审计以后）：测试副本一律只看副本里的假文件夹，绝不碰真的；环境变量只在平时有用
        if (PetStore.IsTestCopy)
        {
            var d = Path.Combine(Store.Root, fakeName);
            Directory.CreateDirectory(d);
            return d;
        }
        if (Environment.GetEnvironmentVariable(envName) is { Length: > 0 } env) return env;
        return WinRead.KnownFolder(known) ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), fallback);
    }

    public string DownloadsFolder => WatchedFolder(WinRead.Downloads, "假的下载文件夹", "Downloads", "DESKPET_DOWNLOADS_DIR");
    public string ScreenshotsFolder => WatchedFolder(WinRead.Screenshots, "假的截图文件夹", @"Pictures\Screenshots", "DESKPET_SCREENSHOTS_DIR");

    /// 会议前举牌提醒（读日历订阅链接）
    internal CalendarSensor Calendar = null!;
    /// 设置页「加日历链接」的结果（这不像链接、已经加过了）
    string? calendarNote;
    static readonly int[] CalendarColors = [0x4F86C6, 0xE0884A, 0x6BA368, 0xB86FC4, 0xD25F6B, 0x3FA7A3];

    /// 设置页里日历那几行
    List<CalendarRow> CalendarRows() => Settings.CalendarFeeds.Select((f, i) =>
    {
        var st = Calendar.Reader.StateOf(f.Url);
        string name = f.Name ?? st?.Calendar?.Name ?? Text.One("win.settings.calendar.unnamed", ("网站", Uri.TryCreate(f.Url, UriKind.Absolute, out var u) && !u.IsFile ? u.Host : Path.GetFileName(new Uri(f.Url).LocalPath)));
        int color = st?.Calendar?.Color ?? CalendarColors[i % CalendarColors.Length];
        (string status, bool bad) = st switch
        {
            null or { Loading: true, Calendar: null } or { Failed: false, Calendar: null } => (Text.One("win.settings.calendar.status.loading"), false),
            { NotCalendar: true } => (Text.One("win.settings.calendar.status.notCalendar"), true),
            { Calendar: null } => (Text.One("win.settings.calendar.status.failed"), true),
            _ => Calendar.CountFor(f.Id) is var n and > 0 ? (Text.One("win.settings.calendar.status.ok", ("个数", $"{n}")), false) : (Text.One("win.settings.calendar.status.none"), false),
        };
        return new CalendarRow(f.Id, name, color, !Settings.CalendarsOff.Contains(f.Id), status, bad);
    }).ToList();

    /// 加一个日历订阅链接（设置页）：整理、查重、存下来、马上去读
    public void AddCalendar(string input)
    {
        if (CalendarFeed.Normalize(input) is not { } url) calendarNote = Text.One("win.settings.calendar.bad");
        else if (Settings.CalendarFeeds.Any(f => f.Url == url)) calendarNote = Text.One("win.settings.calendar.dup");
        else
        {
            calendarNote = null;
            Settings.CalendarFeeds.Add(new CalendarFeed(url));
            SaveSettings();
            Calendar.Changed();
        }
    }

    public void RemoveCalendar(string id)
    {
        Settings.CalendarFeeds.RemoveAll(f => f.Id == id);
        Settings.CalendarsOff.Remove(id);
        calendarNote = null;
        SaveSettings();
        Calendar.Changed();
    }

    /// 读到了日历的名字：记下来（下次没联网也知道叫什么）
    void RememberCalendarNames()
    {
        bool changed = false;
        for (int i = 0; i < Settings.CalendarFeeds.Count; i++)
        {
            var f = Settings.CalendarFeeds[i];
            if (f.Name == null && Calendar.Reader.StateOf(f.Url)?.Calendar?.Name is { } n) { Settings.CalendarFeeds[i] = f with { Name = n }; changed = true; }
        }
        if (changed) SaveSettings();
    }

    /// 陪你一起打字（自测要换假的计数器）
    internal readonly TypingSensor Typing = new();

    void SetUpSensors()
    {
        // 测试副本：感知到的事记一笔（在真机上试联动时对照用）。只记事件的种类和桌宠用到的字，在副本自己的文件夹里
        if (PetStore.IsTestCopy)
        {
            string log = Path.Combine(Store.Root, "联动记录.txt");
            Bus.Subscribe(e =>
            {
                try { File.AppendAllText(log, $"{DateTime.Now:HH:mm:ss} {e}\n"); } catch (IOException) { }
            });
        }
        Calendar = new CalendarSensor(new CalendarFeedReader(() => Settings.CalendarFeeds), () => Settings.CalendarLead, () => Settings.CalendarsOff);
        PropLayer.FileIcon = FileIcon.For;   // 叼来的文件用系统的图标
        Sensors = new SensorHub(Bus, [new IdleSensor(WinRead.SecondsSinceInput), new LateNightSensor(WinRead.SecondsSinceInput, () => DateTime.Now.Hour)]);
        Sensors.SetReminders(Settings.Reminders);
        Sensors.Start(Settings.DisabledSensors);
        Links = new LinkHub(Bus, [new HeatSensor(), new BatterySensor(), new AppsSensor(), new CopySensor(),
            new ScreenshotSensor(ScreenshotsFolder), new DownloadsSensor(DownloadsFolder), Typing, Calendar]);
        foreach (var l in Links.Ready.Where(IsEnabled)) Links.SetEnabled(l, true);
    }

    /// 设置里开 / 关一项联动：存下来，感官跟着开关；关掉的话大家把它带来的道具收起来
    public void SetLink(string id, bool on)
    {
        if (Enum.GetValues<PetLink>().Where(x => Text.KeyOf(x) == id).Select(x => (PetLink?)x).FirstOrDefault() is not { } l) return;   // 不认识的不理
        Settings.LinkSwitches[id] = on;
        Links.SetEnabled(l, on);
        if (!on) Stage.Forget(l);
        if (l == PetLink.Pomodoro) { if (!on) PomodoroTurnedOff(); else PomodoroChanged(); }
        SaveSettings();
    }

    /// 设置页里能真的开关的联动：有感官的 + 番茄钟（它不用感官）
    public IReadOnlySet<PetLink> ReadyLinks => Links.Ready.Append(PetLink.Pomodoro).ToHashSet();

    // MARK: 番茄钟（和 Mac PomodoroClock.swift 一样：每秒走一下表、存盘、托盘提示里写剩余时间、把专注 / 休息派给桌宠。规则在 Tufty.Core 的 Pomodoro）

    /// 菜单里番茄钟那几项的编号：PomodoroBase + PomodoroCommand
    public const int PomodoroBase = 4000;
    double lastPomodoroTick, lastNameCheck;
    Pomodoro Pomo => Settings.Pomodoro;

    /// 启动时：上次没走完的接着算（中间过了太久就停掉），专注中的话桌宠接着看书
    void SetUpPomodoro()
    {
        if (!IsEnabled(PetLink.Pomodoro))
        {
            if (Pomo.IsActive) { Pomo.Stop(); SaveSettings(); }
            return;
        }
        var caught = Pomo.Tick(DateTimeOffset.Now);
        if (caught.Count > 0) SaveSettings();
        if (Pomo.CurrentPhase == Core.Pomodoro.Phase.Focus && Pomo.IsRunning) Stage.Dispatch(new Happening.FocusStarted());
        else foreach (var h in caught.Where(h => h is not Happening.FocusEnded)) Stage.Dispatch(h);
        PomodoroChanged();
    }

    public void Pomodoro(PomodoroCommand c)
    {
        if (!IsEnabled(PetLink.Pomodoro)) return;
        var now = DateTimeOffset.Now;
        var hs = c switch
        {
            PomodoroCommand.Start => Pomo.Start(now),
            PomodoroCommand.Pause => Pomo.Pause(now),
            PomodoroCommand.Resume => Pomo.Resume(now),
            PomodoroCommand.Skip => Pomo.Skip(now),
            _ => Pomo.Stop(),
        };
        foreach (var h in hs) Stage.Dispatch(h);
        SaveSettings();
        PomodoroChanged();
    }

    /// 番茄钟这项联动被关掉：停下来，桌宠放下书
    void PomodoroTurnedOff()
    {
        if (Pomo.IsActive) Pomo.Stop();
        PomodoroChanged();
    }

    /// 每秒一次（只在番茄钟开着、在走的时候有事）
    void PomodoroTick()
    {
        if (!IsEnabled(PetLink.Pomodoro) || !Pomo.IsRunning) return;
        var hs = Pomo.Tick(DateTimeOffset.Now);
        if (hs.Count > 0)
        {
            foreach (var h in hs) Stage.Dispatch(h);
            SaveSettings();
        }
        PomodoroChanged();
    }

    /// 状态变了：刷新托盘提示和面板
    void PomodoroChanged()
    {
        UpdateTrayIcon();
        PanelModel.SetPomodoro(PomodoroInfoNow());
    }

    /// 面板、菜单里显示的那份；番茄钟关掉了是 null
    public PomodoroInfo? PomodoroInfoNow() => IsEnabled(PetLink.Pomodoro) ? new PomodoroInfo(Pomo, DateTimeOffset.Now) : null;

    /// 右键菜单（托盘、桌宠身上）里的「番茄钟」
    public TrayItem? PomodoroMenuItem()
    {
        if (PomodoroInfoNow() is not { } info) return null;
        var sub = new List<TrayItem>();
        void Add(string title, PomodoroCommand? c) => sub.Add(new(c is { } x ? PomodoroBase + (int)x : 0, title, Enabled: c != null));
        if (info.Phase == Core.Pomodoro.Phase.Idle) Add(Text.One("menu.pomodoro.start", ("分钟", $"{info.FocusMinutes}")), PomodoroCommand.Start);
        else
        {
            Add(Text.One(info.Paused ? "menu.pomodoro.resume" : "menu.pomodoro.pause"), info.Paused ? PomodoroCommand.Resume : PomodoroCommand.Pause);
            Add(Text.One(info.Phase == Core.Pomodoro.Phase.Focus ? "menu.pomodoro.skip.focus" : "menu.pomodoro.skip.rest"), PomodoroCommand.Skip);
            Add(Text.One("menu.pomodoro.stop"), PomodoroCommand.Stop);
        }
        sub.Add(TrayItem.Separator);
        Add(info.DoneText, null);
        return new(0, info.Phase == Core.Pomodoro.Phase.Idle ? Text.One("menu.pomodoro.title") : Text.One("menu.pomodoro.title.running", ("状态", info.Summary))) { Sub = sub };
    }

    // MARK: 刚打开、新手介绍、关于（和 Mac applicationDidFinishLaunching、Onboarding.swift、About.swift 一样）

    public static string AppVersion
    {
        get
        {
            if (Packaged.IsPackaged)
            {
                var p = Windows.ApplicationModel.Package.Current.Id.Version;
                return Text.One("about.version.build", ("版本", $"{p.Major}.{p.Minor}.{p.Build}"), ("内部版本", p.Revision.ToString(CultureInfo.InvariantCulture)));
            }
            var assembly = typeof(TuftyApp).Assembly;
            var v = assembly.GetName().Version;
            var id = System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(assembly)?.InformationalVersion.Split('+');
            var build = id is { Length: > 1 } ? id[1][..Math.Min(8, id[1].Length)] : Text.One("about.version.dev");
            return v == null ? build : Text.One("about.version.build", ("版本", $"{v.Major}.{v.Minor}.{v.Build}"), ("内部版本", build));
        }
    }

    /// 刚打开：每只说一句；第一次用就打开新手介绍（老用户已经有桌宠的，直接记成看过了）
    void Greet()
    {
        bool firstRun = AppSettings.NeedsOnboarding(Settings, Store.ListPets().Count);
        if (!firstRun && !Settings.Onboarded)
        {
            Settings.Onboarded = true;
            SaveSettings();
        }
        if (!Stage.IsConcealed)
            // 打招呼的这几秒里不让大脑自己的闲话（比如困了说「晚安」）盖掉它
            foreach (var a in Stage.Actors)
                a.SayImportant(Text.One(a.PetID != null ? "app.say.launch.back" : firstRun ? "app.say.launch.first_run" : "app.say.launch.no_pets"),
                    a.PetID != null ? 3 : firstRun ? 4 : 7, flavored: true);
        // 双击桌宠包打开的：直接去导入（第一次打开也不先弹新手介绍）
        if (PendingPack is { } pack) { PendingPack = null; OpenPackFromOutside(pack); }
        else if (firstRun) ShowOnboarding();
    }

    /// 已经开着又双击了一次 Tufty：藏着的全叫出来，再打开托盘面板，让人看到它在（不再开第二个）
    public void ShowFromOutside(bool launch = false)
    {
        if (!launch) ShowRequests++;
        SetPetsHidden(false, say: !launch);
        // 全都躲在屏幕边上也算「看不见」：一起出来（Mac restoreFromAppIcon 的 setAllDocked(false)）
        if (Stage.AllHidden) Stage.SetAllDocked(false);
        var at = Tray.IconCenter();
        if (at == null)
        {
            // 图标收在「隐藏的图标」里：面板放在主屏右下角
            var work = PanelWindow.PrimaryWork();
            at = (work.Right - 120, work.Bottom + 10);
        }
        ShowPanel(at.Value.X, at.Value.Y, focus: !PetStore.IsTestCopy);
    }

    /// 别处来的桌宠包（双击 .tufty、又开了一个 Tufty）：打开「我的桌宠」拿到前面，弹确认卡片
    public void OpenPackFromOutside(string path)
    {
        ShowPets(null, focus: !PetStore.IsTestCopy);
        // 一次只导入一个（Mac 审计加的）：上一个还在问「要不要导入」，就先说一声
        if (PetsModel.Importing != null)
        {
            PetsModel.SetNotice(new Notice(Text.One("app.share.one_at_a_time"), IsError: true));
            return;
        }
        OpenPack(path);
    }

    public OnboardingWindow? OnboardingWin { get; private set; }
    public readonly AboutWindow AboutWin = new();

    /// 打开新手介绍（开着就拿到前面）。选好照片就接着走新建向导，跳过就留着团子
    public void ShowOnboarding()
    {
        if (OnboardingWin is { IsShown: true } w)
        {
            w.Show(focus: !PetStore.IsTestCopy);
            return;
        }
        var m = new OnboardingModel(MascotImage(), HideKey is { } h ? WinHotKey.Caps(h) : null);
        m.OnPhoto = path =>
        {
            FinishOnboarding();
            ShowCreate(path);
        };
        m.OnSkip = () =>
        {
            FinishOnboarding();
            // 还是团子陪着：告诉一声以后去哪换
            if (Store.ListPets().Count == 0 && !Stage.IsConcealed && Stage.Actor(null) is { } t)
                t.Say(Text.One("app.say.onboarding.skipped"), 6);
        };
        var win = new OnboardingWindow(m);
        win.OnClosed = () => { if (OnboardingWin == win) OnboardingWin = null; };
        OnboardingWin = win;
        win.Show(focus: !PetStore.IsTestCopy);
    }

    /// 看完了（选了照片或者跳过）：记下来，以后不再自动打开
    void FinishOnboarding()
    {
        if (!Settings.Onboarded)
        {
            Settings.Onboarded = true;
            SaveSettings();
        }
        OnboardingWin?.Close();
        OnboardingWin = null;
    }

    /// 默认团子穿卫衣站着的全身照（介绍第一页的插图，和 Mac 一样）
    static System.Windows.Media.ImageSource MascotImage()
    {
        using var look = PetLooks.Make(PetStyle.Hoodie, null, PetDefaults.Shirt, PetDefaults.Skin, dango: true);
        using var still = Portrait.Render(look, 2)!;
        using var data = still.Encode(SKEncodedImageFormat.Png, 100);
        var bmp = new System.Windows.Media.Imaging.BitmapImage();
        bmp.BeginInit();
        bmp.StreamSource = new MemoryStream(data.ToArray());
        bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    public void ShowAbout() => AboutWin.Show(AppVersion, focus: !PetStore.IsTestCopy);

    // MARK: 设置页（和 Mac SettingsBridge 一样：设置页发操作，这里改真的设置、存盘，再把最新状态填回去）

    public readonly SettingsModel SettingsModel = new();
    public readonly SettingsWindow SettingsWin;
    double lastSettingsRefresh;
    /// 录新快捷键时先放开旧的
    bool hotKeyPaused;
    public bool HotKeyPaused => hotKeyPaused;
    /// 刚才改快捷键的结果（被占用了就留着原来的）
    string? hotKeyNote;
    /// 换了语言点了「现在重开」：退出后再开一个
    public bool RelaunchRequested { get; private set; }

    public void ShowSettings(bool focus = true)
    {
        RefreshSettings(force: true);
        SettingsWin.Show(focus);
        lastSettingsRefresh = Now;
    }

    /// 设置页开着就把最新状态填回去（托盘菜单里改了自动躲边、风格……也会同步过来）
    public void RefreshSettings(bool force = false)
    {
        if (!force && !SettingsWin.IsShown) return;
        SettingsModel.State = SettingsStateNow();
    }

    public SettingsState SettingsStateNow()
    {
        var hk = WinHotKey.Effective(Settings.HideHotKey);
        var (state, why) = !Settings.HideHotKeyOn ? (HotKeyState.Off, (string?)null)
            : PetStore.IsTestCopy ? (HotKeyState.Unavailable, Text.One("app.settings.hot_key.test_copy"))
            : HideKey == null && !hotKeyPaused ? (HotKeyState.Unavailable, Text.One("app.settings.hot_key.taken", ("快捷键", WinHotKey.Display(hk))))
            : (HotKeyState.Active, null);
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string path = Store.Root.StartsWith(local, StringComparison.OrdinalIgnoreCase) ? "%LOCALAPPDATA%" + Store.Root[local.Length..] : Store.Root;
        return new SettingsState
        {
            ThemeID = ThemeStore.Shared.Theme.Id,
            PetScale = Settings.PetScale,
            AutoHide = Settings.AutoHide,
            WindowPlay = Settings.WindowPlay,
            Reminders = Settings.Reminders,
            TagalongID = Stage.Follower is { } fo ? fo.PetID ?? DefaultPetID : null,
            TagalongOptions = Stage.Actors.Select(x => (x.PetID ?? DefaultPetID, x.Name)).ToList(),
            TagalongSize = Settings.TagalongSize,
            // 真的感知在 W6：现在每项都只能演示，开关先灰着（存的开关值照样显示）
            Links = Enum.GetValues<PetLink>().Where(l => !Links.Unavailable.Contains(l))
                .Select(l => new LinkInfo(Text.KeyOf(l), l.Name(), l.Detail(), SettingsSheet.LinkSymbol(l), IsEnabled(l), Ready: ReadyLinks.Contains(l))).ToList(),
            Sensors = [SettingsSheet.SensorRow("idle", "zzz", Sensors.IsEnabled("idle")), SettingsSheet.SensorRow("lateNight", "moon.stars.fill", Sensors.IsEnabled("lateNight"))],
            QuietInFullscreen = Settings.QuietInFullscreen,
            CalendarLead = Settings.CalendarLead,
            Calendars = CalendarRows(),
            CalendarNote = calendarNote,
            QuietNow = Stage.Quiet.Reason?.Title(),
            HotKey = hk,
            HotKeyOn = Settings.HideHotKeyOn,
            HotKeyState = state,
            HotKeyWhy = why,
            HotKeyNote = hotKeyNote,
            Login = Login.State,
            DataPath = path,
            Version = AppVersion,
            Language = Settings.Language,
            Voice = VoiceInfoNow(),
        };
    }

    public void PerformSetting(SettingsAction a)
    {
        if (PerformVoiceSetting(a)) return;
        switch (a)
        {
            case SettingsAction.SetTheme t:
                ThemeStore.Shared.Select(t.Id);          // 存盘、说一句在 ThemeChanged 里
                break;
            case SettingsAction.SetPetScale ps:
            {
                double sc = PetSize.Clamp(ps.Scale);
                Stage.PetScale = sc;
                if (ps.Done && sc != Settings.PetScale)
                {
                    Settings.PetScale = sc;
                    SaveSettings();
                    if (!Stage.IsConcealed && Stage.Actors.FirstOrDefault(x => !x.IsHidden) is { } p)
                        p.Say(Text.One(sc > 1.05 ? "app.say.scale.bigger" : sc < 0.95 ? "app.say.scale.smaller" : "app.say.scale.normal"));
                }
                break;
            }
            case SettingsAction.SetAutoHide h: SetAutoHide(h.On); break;
            case SettingsAction.SetTagalong t: RequestFollower(t.Id); break;
            case SettingsAction.SetTagalongSize ts: SetTagalongSize(ts.Size); break;
            case SettingsAction.SetWindowPlay w: if (w.On != Settings.WindowPlay) SetWindowPlay(w.On); break;
            case SettingsAction.SetReminders r:
                if (r.F == Settings.Reminders) break;
                Settings.Reminders = r.F;
                Stage.Reminders = r.F;
                Sensors.SetReminders(r.F);
                SaveSettings();
                break;
            case SettingsAction.SetLink l:
                SetLink(l.Id, l.On);
                break;
            case SettingsAction.SetCalendarLead cl:
                if (!SettingsPage.CalendarLeads.Contains(cl.Minutes)) break;
                Settings.CalendarLead = cl.Minutes;
                SaveSettings();
                Calendar.Changed();
                break;
            case SettingsAction.SetCalendarOn co:
                Settings.CalendarsOff.Remove(co.Id);
                if (!co.On) Settings.CalendarsOff.Add(co.Id);
                SaveSettings();
                Calendar.Changed();
                break;
            case SettingsAction.AddCalendar ac:
                AddCalendar(ac.Url);
                break;
            case SettingsAction.RemoveCalendar rc:
                RemoveCalendar(rc.Id);
                break;
            case SettingsAction.SetSensor se:
                if (Sensors.Sensors.All(x => x.Id != se.Id)) break;
                Sensors.SetEnabled(se.Id, se.On);
                Settings.DisabledSensors.Remove(se.Id);
                if (!se.On) Settings.DisabledSensors.Add(se.Id);
                SaveSettings();
                break;
            case SettingsAction.DemoLink d:
                if (Enum.GetValues<PetLink>().FirstOrDefault(x => Text.KeyOf(x) == d.Id) is var link && Text.KeyOf(link) == d.Id) DemoLink(link);
                break;
            case SettingsAction.SetQuietInFullscreen q:
                Settings.QuietInFullscreen = q.On;
                Stage.QuietInFullscreen = q.On;
                SaveSettings();
                break;
            case SettingsAction.SetLoginItem li:
                ChangeLogin(li.On);
                break;
            case SettingsAction.SetHotKey k:
                ChangeHotKey(k.Key);
                break;
            case SettingsAction.ResetHotKey:
                ChangeHotKey(WinHotKey.HidePetsDefault);
                break;
            case SettingsAction.SetHotKeyOn o:
                hotKeyNote = null;
                Settings.HideHotKeyOn = o.On;
                SaveSettings();
                ApplyHotKey();
                UpdateTrayIcon();
                break;
            case SettingsAction.RecordingHotKey rec:
                hotKeyPaused = rec.On;
                ApplyHotKey();
                break;
            case SettingsAction.ExportDiagnostics:
                ExportDiagnostics();
                break;
            case SettingsAction.RevealData:
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{Store.Root}\"") { UseShellExecute = true });
                break;
            case SettingsAction.Quit:
                Quit();
                break;
            case SettingsAction.SetLanguage lg:
                if (lg.Language == Settings.Language) break;
                Settings.Language = lg.Language;
                SaveSettings();
                break;
            case SettingsAction.ShowOnboarding:
                ShowOnboarding();
                break;
            case SettingsAction.ShowAbout:
                ShowAbout();
                break;
            case SettingsAction.Relaunch:
                RelaunchRequested = true;
                Quit();
                break;
        }
        RefreshSettings();
        RefreshUI();
    }

    /// 换快捷键：先试着注册新的；被占用就留着原来的，并在设置页里说一声。
    /// Windows 的默认键存成 Mac 的默认值（这样 Mac 上看到的是 Mac 的默认 ⌃⌥P）
    void ChangeHotKey(HotKeySpec k)
    {
        hotKeyNote = null;
        if (WinHotKey.Problem(k) != null) return;
        var stored = k == WinHotKey.HidePetsDefault ? HotKeySpec.HidePetsDefault : k;
        var old = Settings.HideHotKey;
        Settings.HideHotKey = stored;
        Settings.HideHotKeyOn = true;
        ApplyHotKey();
        if (!PetStore.IsTestCopy && HideKey == null && WinHotKey.Effective(stored) != WinHotKey.Effective(old))
        {
            hotKeyNote = Text.One("app.settings.hot_key.taken_kept", ("快捷键", WinHotKey.Display(k)), ("原来的快捷键", WinHotKey.Display(WinHotKey.Effective(old))));
            Settings.HideHotKey = old;
            ApplyHotKey();
        }
        SaveSettings();
        UpdateTrayIcon();
    }

    public void Dispose()
    {
        CloseChat();
        CancelChats();
        voiceTask?.Cancel();
        Sensors.StopAll();
        Links.StopAll();
        expiry.Stop();
        foreach (var job in upgrades.Values) job.Cancel();
        Calendar.Reader.Dispose();
        SettingsWin.Close();
        OnboardingWin?.Close();
        AboutWin.Close();
        CreateWin?.Close();
        cutter?.Dispose();
        if (faceGate.Wait(0)) faceCutter?.Dispose();      // 后台还在找五官就不拆（马上退出了）
        ThemeStore.Shared.Changed -= ThemeChanged;
        Panel.Close();
        PetsWin.Close();
        Tray.Dispose();
        Stage.Dispose();
        loop.Dispose();
    }
}
