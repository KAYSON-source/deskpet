using System.Globalization;
using Tufty.Core;
using Tufty.Stage;
using Tufty.Stage.Interop;
using Tufty.UI;

namespace Tufty.App;

/// Tufty 本体：从存档把桌宠放上桌面、驱动舞台、定时存属性、右键菜单。
/// 照着 Mac 版 Sources/DeskPetApp/AppDelegate.swift 的启动和保存部分翻的。
/// 托盘图标、全局快捷键、开机启动、隐藏全部（W3.3）也在这里；设置页、聊天、宠物管理在 W4–W6
sealed class TuftyApp : IDisposable
{
    public readonly PetStore Store;
    public AppSettings Settings;
    public readonly EventBus Bus = new();
    public readonly Win32Desktop Desk = new();
    public readonly Stage.Stage Stage;
    readonly FrameLoop loop = new();
    double lastSave, lastScreenCheck;
    /// 托盘图标、快捷键、系统通知
    public readonly TrayWindow Tray = new();
    /// 开机自动启动（测试副本只记在内存里）
    public readonly ILoginItem Login = PetStore.IsTestCopy ? new MemoryLoginItem() : new RunKeyLoginItem();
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

    public TuftyApp(PetStore store)
    {
        Store = store;
        Settings = store.LoadSettings();
        global::Tufty.Core.Text.Use(global::Tufty.Core.Text.Resolve(Settings.Language, CultureInfo.CurrentUICulture.Name));
        Stage = new Stage.Stage(Bus, Desk)
        {
            AutoHide = Settings.AutoHide,
            PetScale = Settings.PetScale,
            Reminders = Settings.Reminders,
            WindowPlay = Settings.WindowPlay,
            QuietInFullscreen = Settings.QuietInFullscreen,
            LinkEnabled = IsEnabled,
            MenuOpener = ShowMenu,
        };
        PutPetsOnDesk();
        if (Settings.PetsHidden) Stage.SetConcealed(true);
        // 风格：启动时读设置（认不出的用默认）；以后用户换了就记住、让一只桌宠说一句
        ThemeStore.Shared.Load(Settings.ThemeID);
        ThemeStore.Shared.Changed += ThemeChanged;

        Tray.Clicked = (x, y) => ShowTrayMenu(x, y);
        Tray.HotKeyPressed = TogglePetsHidden;
        Tray.WillSleep = () => { SaveAllStats(); Stage.WillSleep(); };
        Tray.DidWake = () => { Stage.DidWake(); screensDirty = true; };
        Tray.DisplayChanged = () => screensDirty = true;
        ApplyHotKey();
        UpdateTrayIcon();
    }

    public double Now => loop.Now;

    /// 这项联动开着吗：设置里有开关就听开关的，没有就按默认（下载、日历、打字默认关）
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

    void PutDefault() => Stage.Add(null, Text.One("app.default_pet.name"), null, PetStyle.Hoodie);

    PetActor Put(PetProfile p)
    {
        var assets = Store.LoadAssets(p);
        var a = Stage.Add(p.Id, p.Name, assets?.Head, p.Style);
        a.Personality = p.Temper;
        a.Persona = p.Voice;
        // 读回属性，补算不在桌面上的这段时间
        a.Stats = (Store.LoadStats(p.Id) ?? new PetStats()).CaughtUp(DateTimeOffset.UtcNow);
        a.LineBook = Store.LoadBook(p.Id);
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
        catch (Exception e) { Console.Error.WriteLine($"保存属性失败：{e.Message}"); }
    }

    public void SaveAllStats() { foreach (var a in Stage.Actors) SaveStats(a); }

    public void SaveSettings()
    {
        try { Store.SaveSettings(Settings); }
        catch (Exception e) { Console.Error.WriteLine($"保存设置失败：{e.Message}"); }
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
        Stage.ResetLinkCooldowns();
        foreach (var h in Happening.Demo(l)) Stage.Dispatch(h, force: true);
        if (Happening.DemoEnd(l) is var (after, end)) Stage.After(after, () => Stage.Dispatch(end, force: true));
    }

    // MARK: 隐藏全部（托盘、快捷键）

    public void TogglePetsHidden() => SetPetsHidden(!Stage.IsConcealed);

    /// 隐藏全部：桌面上一只都不露，只剩托盘图标（变淡）；记进设置，下次启动也藏着
    public void SetPetsHidden(bool on)
    {
        if (on == Stage.IsConcealed) return;
        if (on) SaveAllStats();
        Stage.SetConcealed(on);
        Settings.PetsHidden = on;
        SaveSettings();
        UpdateTrayIcon();
        if (!on && Stage.Actors.Count > 0)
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
        if (!Settings.HideHotKeyOn || PetStore.IsTestCopy) { Tray.SetHotKey(null); return; }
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
        Tray.Show(Stage.IsConcealed, tip);
    }

    // MARK: 托盘菜单（Mac 菜单栏右键的「完整菜单」里 W3 用得到的几项；左键的面板在 W5）

    public enum Cmd { Show = 1, Hide, Feed, UndockAll, DockAll, RecallAll, AutoHide, WindowPlay, Login, Quit }

    /// 托盘菜单现在长什么样（自测直接看这个，不真的弹菜单）
    public List<TrayItem> TrayMenu()
    {
        var items = new List<TrayItem>();
        bool many = Stage.Actors.Count > 1, hidden = Stage.IsConcealed, shown = !hidden;
        items.AddRange(HideItems());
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
        items.Add(ThemeMenu());
        items.Add(TrayItem.Separator);
        items.Add(new((int)Cmd.Quit, Text.One("menu.status.quit")));
        return items;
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

    void ShowTrayMenu(int x, int y) => Run((Cmd)Tray.ShowMenu(TrayMenu(), x, y));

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
            case Cmd.Login: Login.Set(!Login.IsOn); break;
            case Cmd.Quit: Quit(); break;
            case >= (Cmd)ThemeBase when (int)c - ThemeBase < DPTheme.All.Count:
                ThemeStore.Shared.Select(DPTheme.All[(int)c - ThemeBase].Id);
                break;
        }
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
            Frames++;
            if (now - lastSave >= SaveEvery) { lastSave = now; SaveAllStats(); }
            AfterFrame?.Invoke(now);
        });
        SaveAllStats();
    }

    public void Quit() => loop.Stop();

    // MARK: 右键菜单（最基本的几项；完整的菜单在 W4–W6 随功能一起加）

    const uint MF_CHECKED = 0x8, MF_SEPARATOR = 0x800;

    unsafe void ShowMenu(PetActor a, Vec at)
    {
        var m = Native.CreatePopupMenu();
        bool sleeping = a.Mode == PetMode.Sleeping;
        void Item(int id, string key, bool on = false) => Native.AppendMenuW(m, Native.MF_STRING | (on ? MF_CHECKED : 0), id, Text.One(key));
        Item(1, "menu.common.feed");
        Native.AppendMenuW(m, MF_SEPARATOR, 0, "");
        Item(2, "menu.pet.awake", !sleeping);
        Item(3, "menu.pet.sleep", sleeping);
        Item(4, "menu.common.undock", !a.IsHidden);
        Item(5, "menu.common.dock", a.IsHidden);
        Item(6, "menu.common.recall");
        Native.AppendMenuW(m, MF_SEPARATOR, 0, "");
        var hide = HideItems()[1];
        Native.AppendMenuW(m, Native.MF_STRING, 7, hide.Text!);
        Native.AppendMenuW(m, MF_SEPARATOR, 0, "");
        Item(9, "menu.main.quit");
        POINT p;
        Native.GetCursorPos(&p);
        Native.SetForegroundWindow(a.WindowHandle);   // 你右键点了它才弹菜单；不这样菜单点外面不会消失
        int cmd = Native.TrackPopupMenu(m, Native.TPM_RETURNCMD | Native.TPM_RIGHTBUTTON | Native.TPM_NONOTIFY, p.X, p.Y, 0, a.WindowHandle, 0);
        Native.DestroyMenu(m);
        switch (cmd)
        {
            case 1: Stage.SpawnFood(a); break;
            case 2 when sleeping: a.ToggleSleep(); break;
            case 3 when !sleeping: a.ToggleSleep(); break;
            case 4 when a.IsHidden: a.ToggleHide(); break;
            case 5 when !a.IsHidden: a.ToggleHide(); break;
            case 7: SetPetsHidden(true); break;
            case 6:
                var s = Desk.Screens.FirstOrDefault(x => x.Primary) ?? Desk.Screens[0];
                a.Recall(new Vec(s.Visible.MidX, s.Visible.MaxY - 220 * s.Scale));
                break;
            case 9: Quit(); break;
        }
    }

    public void Dispose()
    {
        ThemeStore.Shared.Changed -= ThemeChanged;
        Tray.Dispose();
        Stage.Dispose();
        loop.Dispose();
    }
}
