using Tufty.Core;
using Tufty.Stage;
using Tufty.Stage.Interop;

namespace Tufty.App;

/// `Tufty --watch-desktops [--seconds 180] [--out <文件夹>]`：真的切虚拟桌面时桌宠怎么样。
///
/// 切桌面只能你自己按（Win+Ctrl+← / →，或者任务视图），Tufty 不替你按、也不用没公开的办法切。
/// 它开一个测试窗口、让一只桌宠站在上面，然后在旁边看着、记下来：
/// - 你切到别的桌面时，桌宠是不是跟着你（在你正看着的桌面上、没被系统藏起来）
/// - 站在测试窗口上的那只：窗口留在原来的桌面上了，它应该掉到地上，不会悬在半空
/// - 切回来时测试窗口又出现，一切照常
/// 你来回切过一次、再待 3 秒就结束（最多等 seconds 秒）
sealed class DesktopWatch(TuftyApp app, string outDir, double seconds) : SelfTestScript(app, outDir, "Tufty 虚拟桌面观察（--watch-desktops）", seconds + 60)
{
    Stage.Stage stage => app.Stage;
    readonly VirtualDesktops vd = new();
    TestWindow? fake;

    protected override void Cleanup() => fake?.Dispose();

    static unsafe bool Cloaked(nint h)
    {
        int c = 0;
        return Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, &c, sizeof(int)) == 0 && c != 0;
    }

    /// 你现在看得见这只桌宠吗：在你正看着的桌面上、窗口开着、没被系统藏起来
    bool Seen(PetActor a) => a.WindowVisible && vd.OnCurrent(a.WindowHandle) != false && !Cloaked(a.WindowHandle);

    protected override IEnumerable<Pause> Script()
    {
        if (!vd.Available) { r.Check("能用 Windows 的虚拟桌面接口", false); yield break; }
        if (stage.Actors.Count < 2) stage.Add(null, "二号", null, PetStyle.Hoodie);
        stage.AutoHide = false;
        var main = stage.Ground.FirstOrDefault(s => s.Primary) ?? stage.Ground[0];
        var vf = main.Visible;
        double px = main.Scale;
        int left = (int)(vf.MinX + 260 * px), bottom = (int)-(vf.MinY + 140 * px);
        fake = new TestWindow(new RECT(left, bottom - (int)(260 * px), left + (int)(520 * px), bottom));
        stage.TestPlatformWindows = [fake.Hwnd];
        nint id = fake.Hwnd;
        PetActor a = stage.Actors[0], b = stage.Actors[1];
        yield return Until(3, () => stage.Platforms.Any(p => p.Window == id));
        var top = Box.FromScreen(fake.Visible).MaxY;
        a.Recall(new Vec(Box.FromScreen(fake.Visible).MidX, top + 200 * px));
        b.Recall(new Vec(vf.MaxX - 300 * px, vf.MinY + 100 * px));
        yield return Until(5, () => a.PerchWindow == id && a.Mode != PetMode.Falling);
        r.Check("开始时一只站在测试窗口上", ok);
        r.Note($"测试窗口在桌面 {vd.DesktopOf(id)}；桌宠窗口归哪个桌面：{string.Join("、", stage.Actors.Select(p => vd.DesktopOf(p.WindowHandle)?.ToString() ?? "不归哪个（哪个桌面都有）"))}");
        Console.WriteLine();
        Console.WriteLine("请现在切到另一个虚拟桌面（Win+Ctrl+→；只有一个桌面的话先按 Win+Ctrl+D 新建一个），停 3 秒，再切回来。可以来回几次。");
        Console.WriteLine($"最多等 {seconds:0} 秒。");

        bool away = false, wentAway = false, cameBack = false;
        double lastSwitch = 0;
        int awayChecks = 0, awaySeen = 0, awayFell = 0, backChecks = 0, backSeen = 0;
        double t0 = app.Now;
        foreach (var p in stage.Actors) p.Handle(new PetEvent.UserBack());
        yield return Until(seconds, () =>
        {
            bool here = vd.OnCurrent(id) != false && !Cloaked(id);
            double now = app.Now - t0;
            if (here == away)                           // 刚切了一次
            {
                away = !here;
                lastSwitch = now;
                if (away) wentAway = true; else if (wentAway) cameBack = true;
                r.Note($"{now:0.0} 秒：{(away ? "你切到了别的桌面" : "你切回来了")}；桌宠：{string.Join("、", stage.Actors.Select(p => $"{p.Name} {(Seen(p) ? "看得见" : "看不见")}"))}");
            }
            // 切完过 1.5 秒再看（站在窗口上的要掉下来、落地）
            if (now - lastSwitch > 1.5 && (int)(now * 2) != (int)((now - 1.0 / 60) * 2))
            {
                if (away)
                {
                    awayChecks++;
                    if (stage.Actors.All(Seen)) awaySeen++;
                    if (a.PerchWindow != id && a.Mode != PetMode.Falling) awayFell++;
                }
                else if (wentAway)
                {
                    backChecks++;
                    if (stage.Actors.All(Seen) && here) backSeen++;
                }
            }
            foreach (var p in stage.Actors) if (p.Mode == PetMode.Sleeping) p.Handle(new PetEvent.UserBack());
            return cameBack && !away && now - lastSwitch > 3;
        });
        if (!wentAway)
        {
            r.Check("看到你切了桌面", false, $"{seconds:0} 秒里没看到切桌面");
            yield break;
        }
        r.Check("切到别的桌面时，两只桌宠都跟着你（看得见）", awayChecks > 0 && awaySeen == awayChecks, $"看了 {awayChecks} 次，{awaySeen} 次都看得见");
        r.Check("站在测试窗口上的那只：窗口留在原来的桌面，它掉到了地上", awayChecks > 0 && awayFell > 0, $"看了 {awayChecks} 次，{awayFell} 次已经在地上");
        if (cameBack)
            r.Check("切回来以后一切照常（测试窗口和桌宠都看得见）", backChecks > 0 && backSeen == backChecks, $"看了 {backChecks} 次，{backSeen} 次都正常");
        else
            r.Check("切回来了", false, "最后没切回原来的桌面");
        r.Check("没有一只卡在半空", stage.Actors.All(p => p.Mode != PetMode.Falling));
    }
}
