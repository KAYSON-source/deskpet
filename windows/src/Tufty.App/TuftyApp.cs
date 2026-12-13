using System.Globalization;
using Tufty.Core;
using Tufty.Stage;
using Tufty.Stage.Interop;

namespace Tufty.App;

/// Tufty 本体：从存档把桌宠放上桌面、驱动舞台、定时存属性、右键菜单。
/// 照着 Mac 版 Sources/DeskPetApp/AppDelegate.swift 的启动和保存部分翻的。
/// 托盘图标、全局快捷键、开机启动在 W3.3；设置页、聊天、宠物管理在 W4–W6
sealed class TuftyApp : IDisposable
{
    public readonly PetStore Store;
    public AppSettings Settings;
    public readonly EventBus Bus = new();
    public readonly Win32Desktop Desk = new();
    public readonly Stage.Stage Stage;
    readonly FrameLoop loop = new();
    double lastSave, lastScreenCheck;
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

    // MARK: 运行

    public void Run()
    {
        lastSave = lastScreenCheck = loop.Now;
        loop.Run(now =>
        {
            // 屏幕布局一秒看一次（接上拔掉显示器、改缩放、任务栏挪了）。W3.2 改成听系统通知
            if (now - lastScreenCheck >= 1)
            {
                lastScreenCheck = now;
                if (Desk.RefreshScreens()) Stage.ScreensChanged();
            }
            loop.Fps = Stage.Step(now);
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
            case 6:
                var s = Desk.Screens.FirstOrDefault(x => x.Primary) ?? Desk.Screens[0];
                a.Recall(new Vec(s.Visible.MidX, s.Visible.MaxY - 220 * s.Scale));
                break;
            case 9: Quit(); break;
        }
    }

    public void Dispose()
    {
        Stage.Dispose();
        loop.Dispose();
    }
}
