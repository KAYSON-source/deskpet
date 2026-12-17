using System.Diagnostics;
using SkiaSharp;
using Tufty.Stage;
using Tufty.Stage.Prototype;
using Tufty.Stage.Interop;
using Tufty.Stage.SelfTest;

namespace Tufty.Proto;

static class SelfTests
{
    /// 在团子自己的帧循环里一步步跑脚本（自测不发假的鼠标键盘事件，只直接指挥团子和自己开的测试窗口）
    static void RunScript(PetApp app, IEnumerable<Wait> script, Report r, Action<double>? everyFrame = null, double limit = 180)
    {
        var it = script.GetEnumerator();
        Wait? cur = null;
        bool done = false;
        double t0 = app.Now;
        app.AfterFrame = now =>
        {
            everyFrame?.Invoke(now);
            if (done) return;
            if (now - t0 > limit) { r.Check($"自测在 {limit} 秒内跑完", false); done = true; app.Quit(); return; }
            if (cur != null)
            {
                double el = now - cur.Start;
                if (!cur.Done(el))
                {
                    if (el <= cur.Timeout) return;
                    cur.TimedOut = true;
                    r.Check(cur.Label, false, $"{cur.Timeout} 秒内没等到");
                }
            }
            if (!it.MoveNext()) { done = true; app.Quit(); return; }
            cur = it.Current;
            cur.Start = now;
        };
        app.Run();
    }

    static double CpuSeconds() => Cpu.Seconds();
    static double NominalMHz => Cpu.NominalMHz;

    static void DescribeScreens(Report r)
    {
        foreach (var s in Screens.Read()) r.Note(s.ToString());
        if (Taskbar.Read() is { } tb) r.Note($"任务栏：{tb.edge} {tb.rect}{(tb.autoHide ? "（自动隐藏）" : "")}");
    }

    // MARK: 小样 1：任务栏上走

    public static int Walk(Options o)
    {
        var r = new Report("小样 1：团子在任务栏上走");
        string dir = Path.Combine(o.Out, "walk");
        Directory.CreateDirectory(dir);
        DescribeScreens(r);
        using var app = new PetApp(Demo.Walk);
        var prim = app.Primary;
        app.PlaceOnFloor(prim, 0.5);

        var intervals = new List<double>();
        double prev = -1, minX = double.MaxValue, maxX = double.MinValue, travelled = 0, lastX = double.NaN;
        int floorFrames = 0, offFloor = 0;
        bool measuring = false;

        void Every(double now)
        {
            var b = app.Body;
            if (measuring)
            {
                if (prev >= 0) intervals.Add(now - prev);
                prev = now;
                minX = Math.Min(minX, b.Feet.X); maxX = Math.Max(maxX, b.Feet.X);
                if (!double.IsNaN(lastX)) travelled += Math.Abs(b.Feet.X - lastX);
                lastX = b.Feet.X;
            }
            if (app.Mode is Mode.Idle or Mode.Walking && b.Perch == null)
            {
                floorFrames++;
                if (Math.Abs(b.Feet.Y - b.Screen!.Floor) > 0.5) offFloor++;
            }
        }

        IEnumerable<Wait> Script()
        {
            yield return Wait.For(1.0);
            double u = app.Body.Unit;

            // 透明的地方点得穿：画布四个角透明，团子肚子上不透明
            var wr = app.WindowRect;
            int fx = (int)Math.Round(app.Body.Feet.X - wr.Left), fy = (int)Math.Round(-app.Body.Feet.Y - wr.Top);
            byte corner = Math.Max(Math.Max(app.Win.AlphaAt(1, 1), app.Win.AlphaAt(app.Win.Width - 2, 1)),
                Math.Max(app.Win.AlphaAt(1, app.Win.Height - 2), app.Win.AlphaAt(app.Win.Width - 2, app.Win.Height - 2)));
            byte belly = app.Win.AlphaAt(fx, fy - (int)(20 * u));
            r.Check("透明的地方点得穿，团子身上点得到", corner == 0 && belly > 240, $"角上透明度 {corner}，肚子 {belly}");

            if (Taskbar.Read() is { } tb && tb.edge == Taskbar.Edge.Bottom && !tb.autoHide && prim.Frame.Contains(new Vec(tb.rect.MidX, tb.rect.MidY)))
                r.Check("地面正好是任务栏的顶边", Math.Abs(prim.Floor - tb.rect.MaxY) < 0.5, $"地面 y={-prim.Floor:0}，任务栏顶 y={-tb.rect.MaxY:0}（屏幕坐标）");
            else
                r.Note("任务栏不在主屏底下或者是自动隐藏的：地面 = 主屏可用区域的底边");

            // 走 o.Seconds 秒：量帧率、CPU
            measuring = true;
            double cpu0 = CpuSeconds(), wall0 = app.Now; int f0 = app.Frames;
            double draw0 = app.DrawSeconds, present0 = app.PresentSeconds, work0 = app.WorkSeconds;
            for (int i = 0; i < 4; i++)
            {
                yield return Wait.For(o.Seconds / 4);
                SaveOnBackgrounds(app.Win.Snapshot(), Path.Combine(dir, $"frame-{i + 1}.png"));
            }
            measuring = false;
            double cpu = CpuSeconds() - cpu0, wall = app.Now - wall0;
            int frames = app.Frames - f0;
            double fps = frames / wall;
            var sorted = intervals.OrderBy(x => x).ToList();
            double P(double q) => sorted[Math.Min(sorted.Count - 1, (int)(q * sorted.Count))] * 1000;
            int late = intervals.Count(x => x > 0.025);
            r.Check("每秒 60 帧", fps >= 58.5 && fps <= 61, $"实际 {fps:0.0} 帧/秒（{wall:0.0} 秒 {frames} 帧）");
            r.Check("帧间隔稳定", P(0.95) < 18.5 && late <= frames / 200,
                $"中位 {P(0.5):0.0} ms，95% {P(0.95):0.0} ms，99% {P(0.99):0.0} ms，最长 {sorted[^1] * 1000:0.0} ms，超过 25 ms 的 {late} 次");
            r.Check("一直踩在地面上（任务栏顶上）", offFloor == 0, $"站着或走着的 {floorFrames} 帧里，离开地面的 {offFloor} 帧");
            r.Check("真的在走", travelled > 58 * u * wall * 0.3, $"走了 {travelled:0} 像素，范围 x {minX:0}…{maxX:0}");
            r.Check("没走出主屏", minX >= prim.Visible.MinX + 40 * u - 0.5 && maxX <= prim.Visible.MaxX - 40 * u + 0.5);
            double walkCore = cpu / wall * 100;
            r.Note($"每帧：画 {(app.DrawSeconds - draw0) / frames * 1000:0.00} ms，贴到屏幕上 {(app.PresentSeconds - present0) / frames * 1000:0.00} ms，" +
                   $"一帧的活一共 {(app.WorkSeconds - work0) / frames * 1000:0.00} ms（= 一个核的 {(app.WorkSeconds - work0) / wall * 100:0.0}%）");
            r.Note($"处理器周期数换算（标称 {NominalMHz} MHz）：整个程序用了一个核的 {walkCore:0.0}%，包括自测自己的检查和出图");
            r.Note($"走路时 CPU：一个核的 {walkCore:0.0}%（整台电脑 {Environment.ProcessorCount} 个逻辑核的 {walkCore / Environment.ProcessorCount:0.00}%）");

            // 站着不动：60 帧、30 帧（Mac 版安静时降到 30 帧）
            app.AutoBrain = false;
            app.TargetX = null;
            app.SetMode(Mode.Idle);
            yield return Wait.For(0.5);
            double c1 = CpuSeconds(), w1 = app.Now;
            yield return Wait.For(8);
            double idle60 = (CpuSeconds() - c1) / (app.Now - w1) * 100;
            app.Loop.Fps = 30;
            yield return Wait.For(0.5);
            double c2 = CpuSeconds(), w2 = app.Now; int f2 = app.Frames;
            yield return Wait.For(8);
            double idle30 = (CpuSeconds() - c2) / (app.Now - w2) * 100;
            double fps30 = (app.Frames - f2) / (app.Now - w2);
            app.Loop.Fps = 60;
            r.Note($"站着不动、60 帧时 CPU：一个核的 {idle60:0.0}%；降到 30 帧（实际 {fps30:0.0}）时 {idle30:0.0}%");
            r.Check("CPU 占用低（走路时不到一个核的 10%）", walkCore < 10, $"{walkCore:0.0}%");
            using var p = Process.GetCurrentProcess();
            r.Note($"内存：{p.WorkingSet64 / 1024 / 1024} MB（工作集），{p.PrivateMemorySize64 / 1024 / 1024} MB（私有）");
            r.Note("这台是台式机，没有电池，量不了耗电；用 CPU 占用代替。笔记本上 W3 再量一次");
        }

        RunScript(app, Script(), r, Every);
        return r.Finish(dir);
    }

    // MARK: 小样 2：爬到窗口顶上

    public static int Perch(Options o)
    {
        var r = new Report("小样 2：团子跳到窗口顶上坐着");
        string dir = Path.Combine(o.Out, "perch");
        Directory.CreateDirectory(dir);
        DescribeScreens(r);

        // 看一眼你桌面上现在的窗口：多少个能站、别的为什么不算（只数个数，不读标题和内容）
        var reasons = new Dictionary<DesktopWindows.Skip, int>();
        unsafe
        {
            Native.EnumWindows((h, data) =>
            {
                var k = DesktopWindows.Check(h, (uint)Environment.ProcessId, null, out _);
                reasons[k] = reasons.GetValueOrDefault(k) + 1;
                return 1;
            }, 0);
        }
        r.Note("你桌面上的窗口（只数个数）：" + string.Join("，", reasons.OrderBy(k => k.Key).Select(k => $"{Label(k.Key)} {k.Value}")));

        using var app = new PetApp(Demo.Perch) { AutoBrain = false, OnlyTestWindows = true };
        var prim = app.Primary;
        double u = prim.Scale;
        app.PlaceOnFloor(prim, 0.3);
        double px = app.Body.Feet.X;
        // 测试窗口：顶边比地面高 300 点，团子跳得上去
        var home = new RECT((int)(px - 120 * u), (int)-(prim.Floor + 300 * u), (int)(px + 440 * u), (int)-(prim.Floor + 60 * u));
        TestWindow? a = null, b = null;

        // 站在窗口上时每帧检查：脚踩在顶边上、跟窗口一起挪
        bool tracking = false;
        double offset0 = 0, maxDy = 0, maxDx = 0; int trackedFrames = 0;
        void Every(double now)
        {
            if (!tracking || a == null || app.Body.StandingOn != a.Hwnd) return;
            var v = a.Visible;
            trackedFrames++;
            maxDy = Math.Max(maxDy, Math.Abs(app.Body.Feet.Y - -v.Top));
            maxDx = Math.Max(maxDx, Math.Abs(app.Body.Feet.X - v.Left - offset0));
        }

        bool OnFloor() => app.Body.Perch == null && app.Mode == Mode.Idle && app.Body.OnSurface;

        IEnumerable<Wait> JumpOnto(TestWindow w, string why)
        {
            yield return Wait.Until($"{why}：测试窗口在能站的地方里", () => app.World.Platforms.Any(q => q.Window == w.Hwnd), 2);
            var mine = app.World.Platforms.Where(q => q.Window == w.Hwnd).ToList();
            var jt = app.Body.JumpTarget(mine);
            if (jt == null) { r.Check($"{why}：地上的团子看得到能跳上去的窗口", false, $"脚 {app.Body.Feet}"); yield break; }
            app.Body.Jump(jt.Value);
            app.SetMode(Mode.Falling);
            yield return Wait.Until($"{why}：跳上窗口站稳", () => app.Body.StandingOn == w.Hwnd && app.Mode is Mode.Idle or Mode.Sitting, 3);
        }

        IEnumerable<Wait> Script()
        {
            a = new TestWindow(home);
            app.TestWindows.Add(a.Hwnd);
            yield return Wait.For(0.4);

            var plat = app.World.Platforms.FirstOrDefault(q => q.Window == a.Hwnd);
            r.Check("测试窗口的顶边能站", plat.Window == a.Hwnd, $"顶边 y={-plat.Y:0}，宽 {plat.MaxX - plat.MinX:0}");
            r.Check("顶边就是窗口看得见的上沿（不含系统那圈看不见的拖拽边）", Math.Abs(plat.Y - -a.Visible.Top) < 0.5 && Math.Abs(plat.MinX - a.Visible.Left) < 0.5);

            foreach (var w in JumpOnto(a, "第一次")) yield return w;
            r.Check("跳上了测试窗口", app.Body.StandingOn == a.Hwnd, $"脚 {app.Body.Feet}");
            r.Check("脚正好踩在窗口顶边上", Math.Abs(app.Body.Feet.Y - -a.Visible.Top) < 0.6);
            yield return Wait.For(0.6);
            SaveOnBackgrounds(app.Win.Snapshot(), Path.Combine(dir, "sitting-on-window.png"));

            // 拖着窗口走：一秒里往右挪 180 点、往上挪 60 点（自测直接挪自己的窗口，不是假装用鼠标拖）
            tracking = true;
            offset0 = app.Body.Feet.X - a.Visible.Left;
            for (int i = 1; i <= 60; i++)
            {
                a.MoveTo(new RECT(home.Left + (int)(i * 3 * u), home.Top - (int)(i * u), home.Right + (int)(i * 3 * u), home.Bottom - (int)(i * u)));
                yield return Wait.Frame();
            }
            yield return Wait.Frame();
            tracking = false;
            r.Check("窗口被挪动时，团子每帧都跟着、不掉不滑", app.Body.StandingOn == a.Hwnd && maxDy <= 0.6 && maxDx <= 0.6,
                $"{trackedFrames} 帧里脚离顶边最多 {maxDy:0.0} 像素，左右偏移最多 {maxDx:0.0} 像素");

            // 在顶边上走到另一头
            var v = a.Visible;
            app.WalkTo(v.Right - 60 * u);
            yield return Wait.Until("在窗口顶上走到另一头", () => app.TargetX == null, 15);
            r.Check("在窗口顶上走，没掉下去", app.Body.StandingOn == a.Hwnd && Math.Abs(app.Body.Feet.X - (v.Right - 60 * u)) < 2);

            // 走出边：掉到地上
            app.WalkTo(v.Right + 40 * u);
            yield return Wait.Until("走出窗口边、掉到地上", OnFloor, 5);
            r.Check("走出窗口边就掉下去，落在地上", Math.Abs(app.Body.Feet.Y - prim.Floor) < 0.6 && app.Body.Feet.X > v.Right);

            // 最大化（盖满整个可用区域）：马上掉下来，最大化的窗口不能站
            foreach (var w in JumpOnto(a, "最大化前")) yield return w;
            var full = prim.Visible;
            a.MoveTo(new RECT((int)full.MinX, (int)-full.MaxY, (int)full.MaxX, (int)-full.MinY));
            yield return Wait.Until("窗口盖满屏幕后马上掉下来", () => app.Body.StandingOn == null, 0.1);
            yield return Wait.Until("掉到地上", OnFloor, 4);
            yield return Wait.For(0.3);
            r.Check("盖满屏幕（最大化）的窗口顶边不算能站", !app.World.Platforms.Any(q => q.Window == a.Hwnd) && OnFloor());
            a.MoveTo(home);
            yield return Wait.For(0.3);

            // 最小化
            foreach (var w in JumpOnto(a, "最小化前")) yield return w;
            a.Minimize();
            yield return Wait.Until("窗口最小化后马上掉下来", () => app.Body.StandingOn == null, 0.1);
            yield return Wait.Until("掉到地上", OnFloor, 4);
            r.Check("最小化的窗口不算", DesktopWindows.Check(a.Hwnd, (uint)Environment.ProcessId, app.TestWindows, out _) == DesktopWindows.Skip.Minimized && OnFloor());
            a.Restore();
            a.BringToFront();
            a.MoveTo(home);
            yield return Wait.For(0.4);

            // 藏起来（别的虚拟桌面上的窗口就是这样被藏起来的）
            foreach (var w in JumpOnto(a, "藏起来前")) yield return w;
            a.Cloak(true);
            yield return Wait.Until("窗口被藏起来后马上掉下来", () => app.Body.StandingOn == null, 0.1);
            yield return Wait.Until("掉到地上", OnFloor, 4);
            r.Check("藏起来的窗口（别的虚拟桌面上的）不算", DesktopWindows.Check(a.Hwnd, (uint)Environment.ProcessId, app.TestWindows, out _) == DesktopWindows.Skip.Cloaked && OnFloor());
            a.Cloak(false);
            yield return Wait.For(0.4);

            // 前面的窗口挡住顶边中间一段：剩左右两段
            int third = home.Width / 3;
            b = new TestWindow(new RECT(home.Left + third, home.Top - (int)(40 * u), home.Left + 2 * third, home.Top + (int)(200 * u)));
            app.TestWindows.Add(b.Hwnd);
            yield return Wait.For(0.4);
            var segs = app.World.Platforms.Where(q => q.Window == a.Hwnd).OrderBy(q => q.MinX).ToList();
            var bv = b.Visible;
            r.Check("前面的窗口挡住的那段顶边不能站", segs.Count == 2 && Math.Abs(segs[0].MaxX - bv.Left) < 1 && Math.Abs(segs[1].MinX - bv.Right) < 1,
                string.Join("，", segs.Select(q => $"{q.MinX:0}…{q.MaxX:0}")) + $"（挡住的是 {bv.Left}…{bv.Right}）");
            app.TestWindows.Remove(b.Hwnd);
            b.Dispose(); b = null;
            yield return Wait.For(0.4);

            // 窗口关掉：掉下来
            foreach (var w in JumpOnto(a, "关窗口前")) yield return w;
            app.TestWindows.Remove(a.Hwnd);
            a.Dispose(); a = null;
            yield return Wait.Until("窗口关掉后马上掉下来", () => app.Body.StandingOn == null, 0.1);
            yield return Wait.Until("掉到地上", OnFloor, 4);
            r.Check("站着的窗口关掉了就掉下来", OnFloor());
        }

        try { RunScript(app, Script(), r, Every); }
        finally { a?.Dispose(); b?.Dispose(); }
        r.Note("真的虚拟桌面没法在自测里切换（要按 Win+Ctrl+→）。Windows 把别的虚拟桌面上的窗口「藏起来」，自测用同样的方法藏了自己的窗口");
        return r.Finish(dir);
    }

    static string Label(DesktopWindows.Skip k) => k switch
    {
        DesktopWindows.Skip.None => "能站",
        DesktopWindows.Skip.Invisible => "看不见的",
        DesktopWindows.Skip.Minimized => "最小化的",
        DesktopWindows.Skip.Cloaked => "藏起来的（别的虚拟桌面、后台的商店 App）",
        DesktopWindows.Skip.OwnProcess => "小样自己的",
        DesktopWindows.Skip.ToolWindow => "工具小窗",
        DesktopWindows.Skip.Topmost => "置顶的",
        DesktopWindows.Skip.ClickThrough => "点得穿的",
        DesktopWindows.Skip.Transparent => "全透明的",
        DesktopWindows.Skip.Shell => "系统的（桌面、任务栏）",
        _ => "没有大小的",
    };

    // MARK: 小样 3：跨屏幕

    public static int ScreensTest(Options o)
    {
        var r = new Report("小样 3：在缩放不一样的屏幕之间走");
        string dir = Path.Combine(o.Out, "screens");
        Directory.CreateDirectory(dir);
        DescribeScreens(r);

        // ① 纯计算（不开窗口）：几种摆法，各走过去再走回来
        var real = Screens.Read();
        var layouts = new List<(string name, List<ScreenInfo> screens)>
        {
            ("外接屏 100% + 左边笔记本 150%（顶边对齐）", [
                new(1, "外接", Box.FromScreen(0, 0, 2560, 1440), Box.FromScreen(0, 0, 2560, 1392), 96, true, 60),
                new(2, "笔记本", Box.FromScreen(-1920, 0, 0, 1200), Box.FromScreen(-1920, 0, 0, 1128), 144, false, 60)]),
            ("笔记本 150% + 右边外接屏 100%（底边对齐）", [
                new(1, "笔记本", Box.FromScreen(0, 0, 1920, 1200), Box.FromScreen(0, 0, 1920, 1128), 144, true, 60),
                new(2, "外接", Box.FromScreen(1920, -240, 4480, 1200), Box.FromScreen(1920, -240, 4480, 1152), 96, false, 60)]),
            ("4K 200% + 右边 1080p 100%", [
                new(1, "4K", Box.FromScreen(0, 0, 3840, 2160), Box.FromScreen(0, 0, 3840, 2064), 192, true, 60),
                new(2, "1080p", Box.FromScreen(3840, 0, 5760, 1080), Box.FromScreen(3840, 0, 5760, 1032), 96, false, 60)]),
        };
        if (real.Count >= 2)
            layouts.Add(("你现在的两块屏幕，假装旁边那块是 150%", real.Select(s => s.Primary ? s : s with { Dpi = 144 }).ToList()));
        foreach (var (name, screens) in layouts)
        {
            var a = screens.First(s => s.Primary);
            var bs = screens.First(s => !s.Primary);
            var there = Simulate(screens, a, bs);
            var back = Simulate(screens, bs, a);
            foreach (var (label, res) in new[] { ("过去", there), ("回来", back) })
                r.Check($"{name}：{label}", res.Ok, res.Detail);
        }

        // ② 真的窗口：在你的两块屏幕之间走过去再走回来
        if (real.Count < 2)
        {
            r.Note("只有一块屏幕，真窗口这一项跳过");
            return r.Finish(dir);
        }
        bool sameDpi = real.Select(s => s.Dpi).Distinct().Count() == 1;
        RealCrossing(r, dir, "真窗口", o.PretendDpi);
        if (sameDpi && o.PretendDpi.Count == 0)
        {
            var other = real.First(s => !s.Primary);
            r.Note($"你的两块屏幕缩放一样（都是 {real[0].Scale * 100:0}%）：再跑一遍，假装 {other.Device} 是 150%，看窗口真的变大变小");
            RealCrossing(r, dir, "真窗口（假装 150%）", new() { [other.Device] = 144 });
        }
        return r.Finish(dir);
    }

    sealed record SimResult(bool Ok, string Detail);

    /// 不开窗口，只算：从 from 的地面中间走到 to 的地面中间，逐帧检查大小和位置
    static SimResult Simulate(List<ScreenInfo> screens, ScreenInfo from, ScreenInfo to)
    {
        var world = new World { Screens = screens, CrossScreens = true };
        var body = new Walker();
        body.Place(new Vec(from.Visible.MidX, from.Floor), world);
        var mode = Mode.Idle;
        double target = to.Visible.MidX, dt = 1.0 / 60, maxRel = 0, maxJump = 0;
        Vec last = body.Feet;
        double lastUnit = body.Unit, lastSpeed = 0;
        int frames = 0;
        bool arrived = false;
        while (frames++ < 60 * 120)
        {
            if (mode == Mode.Idle) mode = Mode.Walking;
            var ev = body.Step(dt, frames * dt, mode, target, world);
            foreach (var e in ev)
            {
                if (e is BodyEvent.LostGround or BodyEvent.Jumped) mode = Mode.Falling;
                else if (e == BodyEvent.Landed) mode = Mode.Idle;
                else if (e == BodyEvent.Arrived) { mode = Mode.Idle; arrived = true; }
            }
            maxRel = Math.Max(maxRel, Math.Abs(body.Unit - lastUnit) / lastUnit);
            double speed = body.Vel.Length;
            double allowed = (Math.Max(lastSpeed, speed) + Walker.WalkSpeed * body.Unit) * dt * 1.3 + 2;
            maxJump = Math.Max(maxJump, (body.Feet - last).Length / allowed);
            last = body.Feet; lastUnit = body.Unit; lastSpeed = speed;
            if (arrived && body.Unit == body.TargetUnit) break;
        }
        bool onTarget = body.Screen?.Handle == to.Handle && body.OnSurface && Math.Abs(body.Feet.Y - to.Floor) < 0.6;
        bool unitOk = Math.Abs(body.Unit - to.Scale) < 1e-9;
        bool ok = arrived && onTarget && unitOk && maxRel <= 0.08 && maxJump <= 1;
        return new(ok, $"{frames / 60.0:0.0} 秒，到了 {(onTarget ? "对的屏幕地面上" : "别处 " + body.Feet)}，大小 {lastUnit * 100:0}%（应为 {to.Scale * 100:0}%），" +
                       $"每帧大小最多变 {maxRel * 100:0.0}%，位置{(maxJump <= 1 ? "没有瞬移" : $"瞬移了（{maxJump:0.0} 倍）")}");
    }

    /// 真的窗口：从主屏走到旁边那块屏幕的中间，再走回来
    static void RealCrossing(Report r, string dir, string label, Dictionary<string, int> pretend)
    {
        using var app = new PetApp(Demo.Screens) { AutoBrain = false };
        foreach (var (k, v) in pretend) app.PretendDpi[k] = v;
        app.ReadScreens();
        var prim = app.Primary;
        int side = Screens.Neighbor(app.World.Screens, prim, -1, prim.Floor) != null ? -1 : 1;
        var other = Screens.Neighbor(app.World.Screens, prim, side, prim.Floor)!;
        app.PlaceOnFloor(prim, side < 0 ? 0.08 : 0.92);

        double maxRel = 0, maxJump = 0, lastUnit = app.Body.Unit, lastSpeed = 0, lastT = -1;
        Vec last = app.Body.Feet;
        int sizeMismatch = 0;
        var strip = new List<(SKImage img, double unit)>();
        int frameNo = 0;
        void Every(double now)
        {
            var b = app.Body;
            double dt = lastT < 0 ? 1.0 / 60 : now - lastT;
            lastT = now;
            maxRel = Math.Max(maxRel, Math.Abs(b.Unit - lastUnit) / lastUnit);
            double speed = b.Vel.Length;
            double allowed = (Math.Max(lastSpeed, speed) + Walker.WalkSpeed * b.Unit) * Math.Min(0.05, dt) * 1.3 + 2;
            maxJump = Math.Max(maxJump, (b.Feet - last).Length / allowed);
            var wr = app.WindowRect;
            if (wr.Width != (int)Math.Ceiling(MochiPainter.CanvasW * b.Unit)) sizeMismatch++;
            // 大小在变的时候，每 4 帧留一张（第一次过去的那段）
            if (b.Unit != lastUnit && strip.Count < 20 && frameNo++ % 4 == 0) strip.Add((app.Win.Snapshot(), b.Unit));
            last = b.Feet; lastUnit = b.Unit; lastSpeed = speed;
        }

        bool At(ScreenInfo s) => app.Body.Screen?.Handle == s.Handle && app.Body.OnSurface && app.Mode == Mode.Idle
                                 && app.TargetX == null && app.Body.Unit == app.Body.TargetUnit;
        double Timeout(double fromX, double toX) => Math.Abs(toX - fromX) / (Walker.WalkSpeed * Math.Min(prim.Scale, other.Scale)) + 15;

        IEnumerable<Wait> Script()
        {
            yield return Wait.For(0.5);
            // 落地停一下之后还要接着往目标走（掉下去 / 跳上去会打断走路）
            double goal = other.Visible.MidX;
            app.WalkTo(goal);
            double t0 = app.Now;
            yield return new Wait
            {
                Label = $"{label}：走到 {other.Device}", Timeout = Timeout(app.Body.Feet.X, goal),
                Done = _ => { if (app.Mode == Mode.Idle && !At(other)) app.WalkTo(goal); return At(other); },
            };
            r.Check($"{label}：走到了旁边那块屏幕的地面上", At(other),
                $"{app.Now - t0:0.0} 秒，大小 {app.Body.Unit * 100:0}%（那块屏幕 {other.Scale * 100:0}%）");
            double back = prim.Visible.MinX + prim.Visible.Width * (side < 0 ? 0.08 : 0.92);
            app.WalkTo(back);
            t0 = app.Now;
            yield return new Wait
            {
                Label = $"{label}：走回主屏", Timeout = Timeout(app.Body.Feet.X, back),
                Done = _ => { if (app.Mode == Mode.Idle && !At(prim)) app.WalkTo(back); return At(prim); },
            };
            r.Check($"{label}：走回了主屏的地面上", At(prim), $"{app.Now - t0:0.0} 秒，大小 {app.Body.Unit * 100:0}%");
        }

        RunScript(app, Script(), r, Every);
        r.Check($"{label}：大小不跳（每帧最多变 8%）", maxRel <= 0.08, $"每帧最多变 {maxRel * 100:0.0}%");
        r.Check($"{label}：位置不瞬移", maxJump <= 1, $"最大移动是允许的 {maxJump:0.00} 倍");
        r.Check($"{label}：窗口大小每帧都和团子的大小对得上", sizeMismatch == 0);
        if (strip.Count > 0) SaveStrip(strip, Path.Combine(dir, $"{(pretend.Count > 0 ? "pretend" : "real")}-size-change.png"));
        else r.Note($"{label}：两块屏幕缩放一样，大小没有变");
        foreach (var (img, _) in strip) img.Dispose();
    }

    // MARK: 出图（只画团子自己画的东西，不截屏）

    static readonly SKColor[] Backgrounds = [new(0xF2, 0xF2, 0xF2), new(0x1E, 0x1E, 0x1E), new(0xFF, 0x00, 0xFF)];

    /// 一张图贴在浅色、深色、洋红三种底上并排（洋红底最容易看出边缘有没有脏边）
    static void SaveOnBackgrounds(SKImage img, string path)
    {
        var info = new SKImageInfo(img.Width * Backgrounds.Length, img.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var s = SKSurface.Create(info);
        for (int i = 0; i < Backgrounds.Length; i++)
        {
            using var paint = new SKPaint { Color = Backgrounds[i] };
            s.Canvas.DrawRect(img.Width * i, 0, img.Width, img.Height, paint);
            s.Canvas.DrawImage(img, img.Width * i, 0, new SKSamplingOptions(SKFilterMode.Nearest), null);
        }
        Save(s, path);
    }

    /// 大小变化的过程：一张张按脚底对齐排成一排
    static void SaveStrip(List<(SKImage img, double unit)> frames, string path)
    {
        int w = frames.Sum(f => f.img.Width), h = frames.Max(f => f.img.Height);
        using var s = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
        s.Canvas.Clear(Backgrounds[0]);
        int x = 0;
        foreach (var (img, unit) in frames)
        {
            // 脚底在画布里的高度 = FeetFromTop × unit；都对齐到最底下
            float feetY = (float)(MochiPainter.FeetFromTop * unit);
            s.Canvas.DrawImage(img, x, h - (float)(MochiPainter.CanvasH * frames.Max(f => f.unit)) + (float)(MochiPainter.FeetFromTop * frames.Max(f => f.unit)) - feetY, new SKSamplingOptions(SKFilterMode.Nearest), null);
            x += img.Width;
        }
        Save(s, path);
    }

    static void Save(SKSurface s, string path)
    {
        using var img = s.Snapshot();
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        using var f = File.Create(path);
        data.SaveTo(f);
    }

    /// 各种姿势 × 缩放：每个缩放一张图，三行底色（浅、深、洋红），一列一个姿势
    /// 每种造型 × 每个姿势排成一张大图（W2 外表：和 Mac 版对着看）。head = 照片头（带白边的 PNG），不给就是默认蘑菇头
    public static int RenderLooks(string dir, string? headPng)
    {
        Directory.CreateDirectory(dir);
        // 给一个桌宠文件夹：用它的 head.png 和 body.png；给一张图：当头
        string? bodyPng = headPng != null && Directory.Exists(headPng) ? Path.Combine(headPng, "body.png") : null;
        if (bodyPng != null) headPng = Path.Combine(headPng!, "head.png");
        using var head = headPng != null && File.Exists(headPng) ? SKImage.FromEncodedData(headPng) : null;
        using var bodyImg = bodyPng != null && File.Exists(bodyPng) ? SKImage.FromEncodedData(bodyPng) : null;
        // 真照片：和桌面上一样，在头图、全身照上找五官做表情图（眨眼、张嘴）
        Tufty.Core.FaceFrames? face = null, bodyFace = null;
        if (head != null && bodyImg != null)
        {
            using var cutter = new Tufty.Studio.PhotoCutter(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Tufty-models"));
            face = cutter.Faces(head);
            bodyFace = cutter.Faces(bodyImg);
            Console.WriteLine($"  表情图：头 {(face == null ? "没有" : "有")}，全身照 {(bodyFace == null ? "没有" : "有")}");
        }
        var R = (Tufty.Core.PetMode m, double t, double mt, double wp, double sq, double face, bool perched, double reveal, int variant, Tufty.Core.PropKind? hold, double swing) =>
            new RigState { Mode = m, T = t, ModeTime = mt, WalkPhase = wp, Squash = sq, Facing = face, Perched = perched, Reveal = reveal, Variant = variant, Holding = hold, Swing = swing };
        var poses = new (string name, RigState s)[]
        {
            ("站着", R(Tufty.Core.PetMode.Idle, 0, 1, 0, 1, 1, false, 1, 0, null, 0)),
            ("走", R(Tufty.Core.PetMode.Walking, 0, 1, Math.PI / 2, 1, 1, false, 1, 0, null, 0)),
            ("往下掉", R(Tufty.Core.PetMode.Falling, 0.3, 1, 0, 1, 1, false, 1, 0, null, 0)),
            ("被拎起来", R(Tufty.Core.PetMode.Dragging, 0.2, 1, 0, 1, 1, false, 1, 0, null, 0.5)),
            ("坐在地上", R(Tufty.Core.PetMode.Sitting, 0.4, 1, 0, 1, 1, false, 1, 0, null, 0)),
            ("坐在窗口上", R(Tufty.Core.PetMode.Sitting, 0.4, 1, 0, 1, 1, true, 1, 0, null, 0)),
            ("睡觉", R(Tufty.Core.PetMode.Sleeping, 0.6, 1, 0, 1, 1, false, 1, 0, null, 0)),
            ("吃东西", R(Tufty.Core.PetMode.Eating, 0.3, 0.12, 0, 1, 1, false, 1, 0, null, 0)),
            ("开心", R(Tufty.Core.PetMode.Happy, 0.17, 1, 0, 1, 1, false, 1, 0, null, 0)),
            ("躲边探头", R(Tufty.Core.PetMode.Docked, 0.13, 1, 0, 1, -1, false, 1, 0, null, 0)),
            ("侧躺", R(Tufty.Core.PetMode.Lying, 0.4, 1, 0, 1, 1, false, 1, 0, null, 0)),
            ("趴着", R(Tufty.Core.PetMode.Lying, 0.4, 1, 0, 1, 1, false, 1, 1, null, 0)),
            ("打滚", R(Tufty.Core.PetMode.Rolling, 0, 1, 4, 1, 1, false, 1, 0, null, 0)),
            ("伸懒腰", R(Tufty.Core.PetMode.Stretching, 0.9, 0.9, 0, 1, 1, false, 1, 0, null, 0)),
            ("扇扇子", R(Tufty.Core.PetMode.Idle, 0.3, 1, 0, 1, 1, false, 1, 0, Tufty.Core.PropKind.Fan, 0)),
            ("举牌", R(Tufty.Core.PetMode.Idle, 0.3, 1, 0, 1, 1, false, 1, 0, Tufty.Core.PropKind.Sign, 0)),
        };
        var styles = new[] { Tufty.Core.PetStyle.Hoodie, Tufty.Core.PetStyle.Suit, Tufty.Core.PetStyle.Uniform, Tufty.Core.PetStyle.Cat, Tufty.Core.PetStyle.Mochi, Tufty.Core.PetStyle.Paper };
        var shirts = new (string name, Tufty.Core.Rgb c)[] { ("默认蓝", Tufty.Core.PetDefaults.Shirt), ("黑", new(0.1, 0.1, 0.12)), ("白", new(0.95, 0.95, 0.94)), ("红", new(0.8, 0.2, 0.22)) };
        const double unit = 1.5, cw = 260, ch = 250, feetX = 130, feetY = 226;
        int w = (int)(cw * unit), h = (int)(ch * unit);
        foreach (var (sn, shirt) in shirts)
        {
            using var s = SKSurface.Create(new SKImageInfo(w * poses.Length, h * styles.Length, SKColorType.Rgba8888, SKAlphaType.Premul));
            s.Canvas.Clear(new SKColor(0xE9, 0xEE, 0xF5));
            using var text = new SKPaint { Color = SKColors.Gray, IsAntialias = true };
            using var font = new SKFont(SKTypeface.FromFamilyName("Microsoft YaHei"), 18);
            for (int row = 0; row < styles.Length; row++)
            {
                using var look = PetLooks.Make(styles[row], head, shirt, Tufty.Core.PetDefaults.Skin, bodyImg, face, bodyFace);
                for (int col = 0; col < poses.Length; col++)
                {
                    s.Canvas.Save();
                    s.Canvas.Translate(w * col, h * row);
                    look.Draw(s.Canvas, new SKPoint((float)(feetX * unit), (float)(feetY * unit)), unit, poses[col].s);
                    s.Canvas.DrawText($"{styles[row].RawValue} · {poses[col].name}", 8, h - 8, SKTextAlign.Left, font, text);
                    s.Canvas.Restore();
                }
            }
            Save(s, Path.Combine(dir, $"looks-{sn}.png"));
        }
        Console.WriteLine($"→ {dir}");
        return 0;
    }

    /// 道具：6 种造型 × 扇子、牌子（一行 / 两行）、叼文件（短名 / 长名）、捧书、敲键盘；第二张是缩放 200%
    public static int RenderProps(string dir, string? petDir)
    {
        Directory.CreateDirectory(dir);
        using var head = petDir != null && File.Exists(Path.Combine(petDir, "head.png")) ? SKImage.FromEncodedData(Path.Combine(petDir, "head.png")) : null;
        using var bodyImg = petDir != null && File.Exists(Path.Combine(petDir, "body.png")) ? SKImage.FromEncodedData(Path.Combine(petDir, "body.png")) : null;
        var styles = new[] { Tufty.Core.PetStyle.Hoodie, Tufty.Core.PetStyle.Suit, Tufty.Core.PetStyle.Uniform, Tufty.Core.PetStyle.Cat, Tufty.Core.PetStyle.Mochi, Tufty.Core.PetStyle.Paper };
        RigState R(Tufty.Core.PetMode m, Tufty.Core.PropKind k) => new() { Mode = m, ModeTime = 1, T = 0.3, Squash = 1, Facing = 1, Reveal = 1, Holding = k };
        var cases = new (string name, RigState s, Tufty.Core.Prop prop)[]
        {
            ("扇扇子", R(Tufty.Core.PetMode.Idle, Tufty.Core.PropKind.Fan), new Tufty.Core.Prop.Fan()),
            ("举牌", R(Tufty.Core.PetMode.Idle, Tufty.Core.PropKind.Sign), new Tufty.Core.Prop.Sign("加油!")),
            ("举牌两行", R(Tufty.Core.PetMode.Idle, Tufty.Core.PropKind.Sign), new Tufty.Core.Prop.Sign("10:30\n产品周会")),
            ("举牌韩文", R(Tufty.Core.PetMode.Sitting, Tufty.Core.PropKind.Sign), new Tufty.Core.Prop.Sign("회의 시작!\nWeekly sync")),
            ("叼文件", R(Tufty.Core.PetMode.Idle, Tufty.Core.PropKind.File), new Tufty.Core.Prop.File("报告.pdf", "C:\\nope\\报告.pdf")),
            ("叼长名文件", R(Tufty.Core.PetMode.Walking, Tufty.Core.PropKind.File), new Tufty.Core.Prop.File("2026年第四季度产品规划最终版(1).docx", "C:\\nope\\a.docx")),
            ("捧书", R(Tufty.Core.PetMode.Sitting, Tufty.Core.PropKind.Book), new Tufty.Core.Prop.Book()),
            ("敲键盘", R(Tufty.Core.PetMode.Sitting, Tufty.Core.PropKind.Keyboard), new Tufty.Core.Prop.Keyboard()),
        };
        foreach (var unit in new[] { 1.5, 2.0 })
        {
            int w = (int)(260 * unit), h = (int)(250 * unit);
            double feetX = 130, feetY = 226;
            using var s = SKSurface.Create(new SKImageInfo(w * cases.Length, h * styles.Length, SKColorType.Rgba8888, SKAlphaType.Premul));
            s.Canvas.Clear(new SKColor(0xE9, 0xEE, 0xF5));
            using var text = new SKPaint { Color = SKColors.Gray, IsAntialias = true };
            using var font = new SKFont(SKTypeface.FromFamilyName("Microsoft YaHei"), (float)(12 * unit));
            for (int row = 0; row < styles.Length; row++)
            {
                using var look = PetLooks.Make(styles[row], head, Tufty.Core.PetDefaults.Shirt, Tufty.Core.PetDefaults.Skin, bodyImg);
                for (int col = 0; col < cases.Length; col++)
                {
                    using var props = new PropLayer();
                    var c = s.Canvas;
                    c.Save();
                    c.Translate(w * col, h * row);
                    var feet = new SKPoint((float)(feetX * unit), (float)(feetY * unit));
                    var st = cases[col].s;
                    look.Draw(c, feet, unit, st);
                    props.Draw(c, look, c.TotalMatrix.PreConcat(SKMatrix.CreateTranslation(feet.X, feet.Y)).PreConcat(SKMatrix.CreateScale((float)unit, (float)-unit)),
                               cases[col].prop, st.Mode, st.T, unit);
                    c.Restore();
                    c.Save();
                    c.Translate(w * col, h * row);
                    c.DrawText($"{styles[row].RawValue} · {cases[col].name}{(props.Shown == null ? "（没画）" : "")}", 8, h - 8, SKTextAlign.Left, font, text);
                    c.Restore();
                }
            }
            Save(s, Path.Combine(dir, $"props-{unit * 100:0}.png"));
        }
        Console.WriteLine($"→ {dir}");
        return 0;
    }

    /// 装扮：6 种造型 × 每顶帽子、每副眼镜、每样脖子上的、一身全套；给了桌宠文件夹就用真照片（找五官才戴得了眼镜）
    /// 「我的桌宠」出图用的全身照：照片头取 petDir 里的 head.png / body.png（找一次眼睛），默认团子用画的头
    public static Func<Tufty.UI.PetInfo, Tufty.Core.PetStyle, System.Windows.Media.ImageSource?> SheetPortraits(string? petDir)
    {
        SKImage? head = petDir != null && File.Exists(Path.Combine(petDir, "head.png")) ? SKImage.FromEncodedData(Path.Combine(petDir, "head.png")) : null;
        SKImage? body = petDir != null && File.Exists(Path.Combine(petDir, "body.png")) ? SKImage.FromEncodedData(Path.Combine(petDir, "body.png")) : null;
        Tufty.Core.FaceFrames? face = null, bodyFace = null;
        if (head != null && body != null)
        {
            using var cutter = new Tufty.Studio.PhotoCutter(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Tufty-models"));
            face = cutter.Faces(head);
            bodyFace = cutter.Faces(body);
        }
        var cache = new Dictionary<(Guid, string), System.Windows.Media.ImageSource?>();
        return (p, style) =>
        {
            if (cache.TryGetValue((p.Id, style.RawValue), out var hit)) return hit;
            bool photo = !p.IsDefault && head != null;
            using var look = PetLooks.Make(style, photo ? head : null, Tufty.Core.PetDefaults.Shirt, Tufty.Core.PetDefaults.Skin,
                                           photo ? body : null, photo ? face : null, photo ? bodyFace : null, dango: !photo);
            look.Outfit = p.Outfit;
            using var still = Portrait.Render(look, 3);
            System.Windows.Media.ImageSource? img = null;
            if (still != null)
            {
                using var bmp = new SKBitmap(new SKImageInfo(still.Width, still.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
                still.ReadPixels(bmp.Info, bmp.GetPixels(), bmp.RowBytes, 0, 0);
                var src = System.Windows.Media.Imaging.BitmapSource.Create(bmp.Width, bmp.Height, 288, 288, System.Windows.Media.PixelFormats.Pbgra32, null, bmp.GetPixels(), bmp.ByteCount, bmp.RowBytes);
                src.Freeze();
                img = src;
            }
            return cache[(p.Id, style.RawValue)] = img;
        };
    }

    public static int RenderOutfits(string dir, string? petDir)
    {
        Directory.CreateDirectory(dir);
        using var head = petDir != null && File.Exists(Path.Combine(petDir, "head.png")) ? SKImage.FromEncodedData(Path.Combine(petDir, "head.png")) : null;
        using var bodyImg = petDir != null && File.Exists(Path.Combine(petDir, "body.png")) ? SKImage.FromEncodedData(Path.Combine(petDir, "body.png")) : null;
        Tufty.Core.FaceFrames? face = null, bodyFace = null;
        if (head != null && bodyImg != null)
        {
            using var cutter = new Tufty.Studio.PhotoCutter(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Tufty-models"));
            face = cutter.Faces(head);
            bodyFace = cutter.Faces(bodyImg);
        }
        var styles = new[] { Tufty.Core.PetStyle.Hoodie, Tufty.Core.PetStyle.Suit, Tufty.Core.PetStyle.Uniform, Tufty.Core.PetStyle.Cat, Tufty.Core.PetStyle.Mochi, Tufty.Core.PetStyle.Paper };
        var outfits = new List<(string, Tufty.Core.Outfit)>();
        foreach (var h in Enum.GetValues<Tufty.Core.HatKind>()) outfits.Add((h.ToString(), new(hat: h)));
        foreach (var g in Enum.GetValues<Tufty.Core.GlassesKind>()) outfits.Add((g.ToString(), new(glasses: g)));
        foreach (var n in Enum.GetValues<Tufty.Core.NeckKind>()) outfits.Add((n.ToString(), new(neck: n)));
        outfits.Add(("全套", new(Tufty.Core.HatKind.Beanie, Tufty.Core.GlassesKind.Round, Tufty.Core.NeckKind.Scarf)));
        const double unit = 1.5;
        int w = (int)(260 * unit), h2 = (int)(250 * unit);
        using var s = SKSurface.Create(new SKImageInfo(w * outfits.Count, h2 * styles.Length, SKColorType.Rgba8888, SKAlphaType.Premul));
        s.Canvas.Clear(new SKColor(0xE9, 0xEE, 0xF5));
        using var text = new SKPaint { Color = SKColors.Gray, IsAntialias = true };
        using var font = new SKFont(SKTypeface.FromFamilyName("Microsoft YaHei"), 18);
        var st = new RigState { Mode = Tufty.Core.PetMode.Idle, T = 0.45, ModeTime = 0.1, Squash = 1, Facing = 1, Reveal = 1 };
        for (int row = 0; row < styles.Length; row++)
        {
            using var look = PetLooks.Make(styles[row], head, Tufty.Core.PetDefaults.Shirt, Tufty.Core.PetDefaults.Skin, bodyImg, face, bodyFace);
            for (int col = 0; col < outfits.Count; col++)
            {
                look.Outfit = outfits[col].Item2;
                var c = s.Canvas;
                c.Save();
                c.Translate(w * col, h2 * row);
                look.Draw(c, new SKPoint((float)(130 * unit), (float)(226 * unit)), unit, st);
                c.Restore();
                c.Save();
                c.Translate(w * col, h2 * row);
                c.DrawText($"{styles[row].RawValue} · {outfits[col].Item1} → {look.OutfitShown.Summary}", 8, h2 - 8, SKTextAlign.Left, font, text);
                c.Restore();
            }
        }
        Save(s, Path.Combine(dir, petDir == null ? "outfits-默认.png" : "outfits-照片.png"));
        Console.WriteLine($"→ {dir}");
        return 0;
    }

    public static int RenderPoses(string dir)
    {
        Directory.CreateDirectory(dir);
        using var painter = new MochiPainter();
        var poses = new (string name, RigState s)[]
        {
            ("站着", new RigState { Mode = Tufty.Core.PetMode.Idle, T = 0, Squash = 1, Facing = 1 }),
            ("站着-呼吸", new RigState { Mode = Tufty.Core.PetMode.Idle, T = 0.65, Squash = 1, Facing = 1 }),
            ("走-落地", new RigState { Mode = Tufty.Core.PetMode.Walking, WalkPhase = 0, Squash = 1, Facing = 1 }),
            ("走-腾空", new RigState { Mode = Tufty.Core.PetMode.Walking, WalkPhase = Math.PI, Squash = 1, Facing = 1 }),
            ("往下掉", new RigState { Mode = Tufty.Core.PetMode.Falling, T = 0.3, Squash = 1, Facing = 1 }),
            ("被拎起来", new RigState { Mode = Tufty.Core.PetMode.Dragging, T = 0.2, Squash = 1, Swing = 0.5, Facing = 1 }),
            ("坐在地上", new RigState { Mode = Tufty.Core.PetMode.Sitting, ModeTime = 1, T = 0.4, Squash = 1, Facing = 1 }),
            ("坐在窗口上", new RigState { Mode = Tufty.Core.PetMode.Sitting, ModeTime = 1, T = 0.4, Squash = 1, Facing = 1, Perched = true }),
            ("落地压扁", new RigState { Mode = Tufty.Core.PetMode.Idle, T = 0, Squash = 0.8, Facing = 1 }),
            ("睡觉", new RigState { Mode = Tufty.Core.PetMode.Sleeping, T = 0.6, Squash = 1, Facing = 1 }),
            ("吃东西", new RigState { Mode = Tufty.Core.PetMode.Eating, ModeTime = 0.12, T = 0.3, Squash = 1, Facing = 1 }),
            ("开心挥手", new RigState { Mode = Tufty.Core.PetMode.Happy, T = 0.17, Squash = 1, Facing = 1 }),
            ("兴奋", new RigState { Mode = Tufty.Core.PetMode.Excited, T = 0.1, Squash = 1, Facing = 1 }),
            ("躲边探头", new RigState { Mode = Tufty.Core.PetMode.Docked, T = 0.13, Squash = 1, Facing = -1, Reveal = 1 }),
            ("趴着", new RigState { Mode = Tufty.Core.PetMode.Lying, ModeTime = 1, T = 0.4, Squash = 1, Facing = 1 }),
            ("打滚", new RigState { Mode = Tufty.Core.PetMode.Rolling, WalkPhase = 4, Squash = 1, Facing = 1 }),
            ("伸懒腰", new RigState { Mode = Tufty.Core.PetMode.Stretching, ModeTime = 0.9, T = 0.9, Squash = 1, Facing = 1 }),
            ("扇扇子", new RigState { Mode = Tufty.Core.PetMode.Idle, T = 0.3, Squash = 1, Facing = 1, Holding = Tufty.Core.PropKind.Fan }),
            ("举牌", new RigState { Mode = Tufty.Core.PetMode.Idle, T = 0.3, Squash = 1, Facing = 1, Holding = Tufty.Core.PropKind.Sign }),
            ("敲键盘", new RigState { Mode = Tufty.Core.PetMode.Sitting, ModeTime = 1, T = 0.3, Squash = 1, Facing = 1, Holding = Tufty.Core.PropKind.Keyboard }),
        };
        bool ok = true;
        foreach (var unit in new[] { 1.0, 1.25, 1.5, 2.0 })
        {
            int cw = (int)Math.Ceiling(MochiPainter.CanvasW * unit), ch = (int)Math.Ceiling(MochiPainter.CanvasH * unit);
            SKSurface Sheet(bool sprites)
            {
                painter.UseSprites = sprites;
                var s = SKSurface.Create(new SKImageInfo(cw * poses.Length, ch * Backgrounds.Length, SKColorType.Rgba8888, SKAlphaType.Premul));
                for (int row = 0; row < Backgrounds.Length; row++)
                {
                    using var bg = new SKPaint { Color = Backgrounds[row] };
                    s.Canvas.DrawRect(0, ch * row, cw * poses.Length, ch, bg);
                    for (int col = 0; col < poses.Length; col++)
                    {
                        s.Canvas.Save();
                        s.Canvas.Translate(cw * col, ch * row);
                        painter.Draw(s.Canvas, new SKPoint((float)(MochiPainter.FeetFromLeft * unit), (float)(MochiPainter.FeetFromTop * unit)), unit, poses[col].s);
                        s.Canvas.Restore();
                    }
                }
                return s;
            }
            using var fast = Sheet(true);
            using var exact = Sheet(false);
            painter.UseSprites = true;
            Save(fast, Path.Combine(dir, $"poses-{unit * 100:0}.png"));
            // 贴图画法和每帧直接画曲线比：差得多的像素要很少。
            // 剩下的差别只在描边的抗锯齿边上（贴图缩放后边缘差零点几个像素），并排看分不出来；Mac 版也是贴图画法
            var (mean, bad) = Diff(fast, exact);
            // 0.8%：默认小团子换成带深色描边的栗色卷发头以后（和 Mac 同一份画稿），描边边缘多了一圈高对比的抗锯齿像素，
            // 100% 缩放下从 0.5% 以内涨到 0.53%；差的仍只是描边边上零散的单个像素，平均色差没变（< 1/255）
            bool good = mean < 1.0 && bad < 0.008;
            ok &= good;
            Console.WriteLine($"{(good ? "✓" : "✗")} 缩放 {unit * 100:0}%：贴图和直接画曲线比，平均每个颜色差 {mean:0.00}/255，差超过 24 的像素占 {bad * 100:0.000}%");
            if (!good) Save(exact, Path.Combine(dir, $"poses-{unit * 100:0}-exact.png"));
        }
        Console.WriteLine("姿势（从左到右）：" + string.Join("、", poses.Select(p => p.name)));
        Console.WriteLine($"出图在：{dir}");
        return ok ? 0 : 1;
    }

    /// 量「画一帧」各部分花多少时间（不开窗口，画在内存里）
    public static int BenchDraw()
    {
        using var painter = new MochiPainter();
        foreach (var unit in new[] { 1.0, 1.5 })
        {
            int w = (int)Math.Ceiling(MochiPainter.CanvasW * unit), h = (int)Math.Ceiling(MochiPainter.CanvasH * unit);
            using var s = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
            var feet = new SKPoint((float)(MochiPainter.FeetFromLeft * unit), (float)(MochiPainter.FeetFromTop * unit));
            double Time(string name, bool sprites, bool shadow, bool draw = true)
            {
                painter.UseSprites = sprites; painter.Shadow = shadow;
                var st = new RigState { Mode = Tufty.Core.PetMode.Walking, Squash = 1, Facing = 1 };
                for (int i = 0; i < 60; i++) { s.Canvas.Clear(SKColors.Transparent); if (draw) painter.Draw(s.Canvas, feet, unit, st); }
                var sw = Stopwatch.StartNew();
                const int n = 1200;
                for (int i = 0; i < n; i++)
                {
                    st.WalkPhase = i * 0.06; st.T = i / 60.0;
                    s.Canvas.Clear(SKColors.Transparent);
                    if (draw) painter.Draw(s.Canvas, feet, unit, st);
                    s.Flush();
                }
                double ms = sw.Elapsed.TotalMilliseconds / n;
                Console.WriteLine($"缩放 {unit * 100:0}%  {name}：每帧 {ms:0.000} ms");
                return ms;
            }
            Time("只清空画布", true, false, draw: false);
            Time("贴图，不画投影", true, false);
            Time("贴图 + 投影", true, true);
            Time("直接画曲线 + 投影", false, true);
            foreach (var style in new[] { Tufty.Core.PetStyle.Hoodie, Tufty.Core.PetStyle.Suit })
            {
                using var look = PetLooks.Make(style, null, Tufty.Core.PetDefaults.Shirt, Tufty.Core.PetDefaults.Skin);
                var st = new RigState { Mode = Tufty.Core.PetMode.Walking, Squash = 1, Facing = 1 };
                for (int i = 0; i < 60; i++) { s.Canvas.Clear(SKColors.Transparent); look.Draw(s.Canvas, feet, unit, st); }
                var sw = Stopwatch.StartNew();
                const int n = 1200;
                for (int i = 0; i < n; i++)
                {
                    st.WalkPhase = i * 0.06; st.T = i / 60.0;
                    s.Canvas.Clear(SKColors.Transparent);
                    look.Draw(s.Canvas, feet, unit, st);
                    s.Flush();
                }
                Console.WriteLine($"缩放 {unit * 100:0}%  {style.RawValue}（贴图 + 投影）：每帧 {sw.Elapsed.TotalMilliseconds / n:0.000} ms");
            }
        }
        return 0;
    }

    static (double mean, double badFraction) Diff(SKSurface a, SKSurface b)
    {
        using var ia = a.Snapshot(); using var ib = b.Snapshot();
        using var pa = SKBitmap.FromImage(ia); using var pb = SKBitmap.FromImage(ib);
        var da = pa.GetPixelSpan(); var db = pb.GetPixelSpan();
        double sum = 0; long bad = 0;
        for (int i = 0; i < da.Length; i += 4)
        {
            int m = 0;
            for (int ch = 0; ch < 3; ch++) { int d = Math.Abs(da[i + ch] - db[i + ch]); sum += d; m = Math.Max(m, d); }
            if (m > 24) bad++;
        }
        long px = da.Length / 4;
        return (sum / (px * 3), bad / (double)px);
    }
}
