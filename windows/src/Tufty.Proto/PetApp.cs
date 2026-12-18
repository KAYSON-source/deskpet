using System.Diagnostics;
using SkiaSharp;
using Tufty.Stage;
using Tufty.Stage.Prototype;
using Tufty.Stage.Interop;

namespace Tufty.Proto;

public enum Demo { Walk, Perch, Screens }

/// 一只团子在桌面上：透明窗口 + 身体 + 一个很简单的「大脑」（小样用：走走停停、跳上窗口、去另一块屏幕）。
/// 真正的大脑（饿、困、说话……）W1 照 Mac 版 PetBrain 翻
public sealed unsafe class PetApp : IDisposable
{
    public readonly Demo Demo;
    public readonly LayeredWindow Win;
    public readonly MochiPainter Painter = new();
    public readonly FrameLoop Loop = new();
    public readonly Walker Body = new();
    public readonly World World = new();

    public Mode Mode { get; private set; } = Mode.Falling;
    double modeStart;
    public double? TargetX;
    double idleUntil;
    readonly Random rng = new(7);

    /// 大脑自己拿主意（自测时关掉，由自测指挥）
    public bool AutoBrain = true;
    /// 自测开的测试窗口：也当成别的 App 的窗口
    public readonly HashSet<nint> TestWindows = [];
    /// 自测：只站自测自己开的窗口（你桌面上别的窗口照样读、照样算，但不去站，结果才稳定）
    public bool OnlyTestWindows;
    /// 每帧画完、贴到屏幕上之后调用（自测在这里检查）
    public Action<double>? AfterFrame;
    /// 假装某块屏幕的缩放是多少（跨屏小样：两块屏幕缩放一样时，也能看大小怎么变）。key = 屏幕设备名
    public Dictionary<string, int> PretendDpi = [];

    double lastPlatformPoll = -1, lastScreenRead = -1, last = -1;
    public double Now => Loop.Now;
    public double T { get; private set; }

    // 这一帧窗口放在哪、多大（屏幕坐标）
    public RECT WindowRect { get; private set; }
    public int Frames { get; private set; }
    /// 一共花在「画」和「贴到屏幕上」的时间（量 CPU 花在哪）
    public double DrawSeconds, PresentSeconds;

    public PetApp(Demo demo)
    {
        Demo = demo;
        Win = new LayeredWindow(OnMessage);
        World.CrossScreens = demo == Demo.Screens;
        ReadScreens();
    }

    public void ReadScreens()
    {
        var list = Screens.Read();
        if (PretendDpi.Count > 0)
            list = list.Select(s => PretendDpi.TryGetValue(s.Device, out var d) ? s with { Dpi = d } : s).ToList();
        World.Screens = list;
    }

    public ScreenInfo Primary => World.Screens.First(s => s.Primary);

    /// 放到某块屏幕的地面上（x = 那块屏幕可用区域里的位置，0…1）
    public void PlaceOnFloor(ScreenInfo s, double fx)
    {
        Body.Place(new Vec(s.Visible.MinX + s.Visible.Width * fx, s.Floor), World);
        SetMode(Mode.Idle);
        idleUntil = Now + 0.8;
    }

    public void SetMode(Mode m)
    {
        if (m != Mode) modeStart = Now;
        Mode = m;
    }

    public void WalkTo(double x) { TargetX = x; SetMode(Mode.Walking); }

    public void Run()
    {
        Win.Show();
        Loop.Run(Frame);
    }

    public void Quit() => Loop.Stop();

    // MARK: 每帧

    void Frame(double now)
    {
        long start = Stopwatch.GetTimestamp();
        FrameWork(now);
        WorkSeconds += (Stopwatch.GetTimestamp() - start) / (double)Stopwatch.Frequency;
        AfterFrame?.Invoke(now);
    }

    /// 一共花在每帧的活上的时间（读屏幕、读窗口、算身体、画、贴），不算自测自己的检查
    public double WorkSeconds;

    void FrameWork(double now)
    {
        double dt = last < 0 ? 1.0 / 60 : Math.Min(0.05, now - last);
        last = now;
        T += dt;
        Frames++;

        // 屏幕一秒读一次（任务栏显示 / 隐藏、接上拔掉显示器、改缩放）
        if (now - lastScreenRead > 1) { ReadScreens(); lastScreenRead = now; }
        // 窗口顶边一秒读 4 次；站在窗口上时每帧单独读那一个窗口，拖窗口时跟得紧
        if (Demo == Demo.Perch)
        {
            var u = Body.Unit;
            var areas = World.Screens.Select(s => s.Visible).ToList();
            // 每帧读脚下那个窗口：最大化了、挪到屏幕顶上去了，这一帧就算站不住（不会先跟着窗口飞到屏幕顶再掉）
            World.FrameOf = id => DesktopWindows.FrameOf(id, TestWindows) is { } f && PlatformFinder.AreaFor(f, areas, 200 * u, u) != null ? f : null;
            if (now - lastPlatformPoll >= 0.25)
            {
                lastPlatformPoll = now;
                var found = PlatformFinder.Find(DesktopWindows.Read(TestWindows), areas, 200 * u, u);
                World.Platforms = OnlyTestWindows ? found.Where(p => TestWindows.Contains(p.Window)).ToList() : found;
            }
        }

        var events = Body.Step(dt, now, Mode, TargetX, World);
        foreach (var e in events) Handle(e, now);
        if (AutoBrain) Think(now);
        Render();
    }

    void Handle(BodyEvent e, double now)
    {
        switch (e)
        {
            case BodyEvent.LostGround or BodyEvent.Jumped:
                SetMode(Mode.Falling);
                break;
            case BodyEvent.Landed:
                SetMode(Body.Perch != null ? Mode.Sitting : Mode.Idle);
                idleUntil = now + (Body.Perch != null ? 3 + rng.NextDouble() * 3 : 1 + rng.NextDouble() * 1.5);
                break;
            case BodyEvent.Arrived:
                SetMode(Body.Perch != null ? Mode.Sitting : Mode.Idle);
                TargetX = null;
                idleUntil = now + 1.5 + rng.NextDouble() * 2.5;
                break;
        }
    }

    int nextScreen;
    void Think(double now)
    {
        if (Mode is not (Mode.Idle or Mode.Sitting) || now < idleUntil) return;
        var s = Body.Screen ?? Primary;
        double u = Body.Unit;
        if (Demo == Demo.Perch && Body.Perch == null && Body.JumpTarget(World.Platforms) is { } jt && rng.NextDouble() < 0.7)
        {
            Body.Jump(jt);
            SetMode(Mode.Falling);
            return;
        }
        if (Body.Perch is { } p)
        {
            // 在窗口上：在顶边上走一走；有时候走出边，掉下去
            bool off = rng.NextDouble() < 0.3;
            WalkTo(off ? (rng.NextDouble() < 0.5 ? p.MinX - 30 * u : p.MaxX + 30 * u)
                       : p.MinX + 40 * u + rng.NextDouble() * Math.Max(1, p.MaxX - p.MinX - 80 * u));
            return;
        }
        if (Demo == Demo.Screens && World.Screens.Count > 1)
        {
            // 去另一块屏幕的中间
            var others = World.Screens.Where(o => o.Handle != s.Handle).ToList();
            var o = others[nextScreen++ % others.Count];
            WalkTo(o.Visible.MidX);
            return;
        }
        WalkTo(s.Visible.MinX + 100 * u + rng.NextDouble() * Math.Max(1, s.Visible.Width - 200 * u));
    }

    // MARK: 画

    public RigState Rig => new()
    {
        T = T, Mode = Enum.Parse<Tufty.Core.PetMode>(Mode.ToString()), ModeTime = Now - modeStart, WalkPhase = Body.WalkPhase, Facing = Body.Facing,
        Squash = Body.Squash, Swing = Body.Swing, Perched = Body.Perch != null,
    };

    void Render()
    {
        double u = Body.Unit;
        int w = (int)Math.Ceiling(MochiPainter.CanvasW * u), h = (int)Math.Ceiling(MochiPainter.CanvasH * u);
        // 脚底在屏幕上的位置（可以是小数）。窗口只能放在整数像素上，零头画进画布里，走得慢也不会一格一格地跳
        double fx = Body.Feet.X, fy = -Body.Feet.Y;
        double left = fx - MochiPainter.FeetFromLeft * u, top = fy - MochiPainter.FeetFromTop * u;
        int wx = (int)Math.Floor(left), wy = (int)Math.Floor(top);
        long t0 = Stopwatch.GetTimestamp();
        var c = Win.BeginFrame(w, h);
        Painter.Draw(c, new SKPoint((float)(fx - wx), (float)(fy - wy)), u, Rig);
        long t1 = Stopwatch.GetTimestamp();
        Win.Present(wx, wy);
        long t2 = Stopwatch.GetTimestamp();
        DrawSeconds += (t1 - t0) / (double)Stopwatch.Frequency;
        PresentSeconds += (t2 - t1) / (double)Stopwatch.Frequency;
        WindowRect = new RECT(wx, wy, wx + w, wy + h);
    }

    // MARK: 鼠标（你真的用手拖它；自测不发假的鼠标事件）

    bool dragging;

    nint? OnMessage(nint hwnd, uint msg, nint wp, nint lp)
    {
        switch (msg)
        {
            case Native.WM_MOUSEACTIVATE:
                return Native.MA_NOACTIVATE;                        // 点它不抢焦点
            case Native.WM_LBUTTONDOWN:
                if (Win32Desktop.ReadCursor() is not { } start) return 0;
                dragging = true;
                Native.SetCapture(hwnd);
                Body.BeginDrag(start, Now);
                SetMode(Mode.Dragging);
                return 0;
            case Native.WM_MOUSEMOVE when dragging:
                if (Win32Desktop.ReadCursor() is { } moved) Body.DragMoved(moved, Now);
                return 0;
            case Native.WM_LBUTTONUP when dragging:
                dragging = false;
                Native.ReleaseCapture();
                bool poke = Win32Desktop.ReadCursor() is { } up && Body.Release(up, Now);
                if (poke) Body.Hop(520);                            // 点一下：开心地蹦一下
                SetMode(Mode.Falling);
                return 0;
            case Native.WM_CAPTURECHANGED when dragging:
                dragging = false;
                SetMode(Mode.Falling);
                return 0;
            case Native.WM_RBUTTONUP:
                ShowMenu(hwnd);
                return 0;
            case Native.WM_DPICHANGED:
                return 0;                                           // 大小我们自己管（跟着脚下那块屏幕平滑变），不用系统建议的
            case Native.WM_DISPLAYCHANGE or Native.WM_SETTINGCHANGE:
                lastScreenRead = -1;                                // 屏幕或任务栏变了：下一帧马上重读
                return null;
        }
        return null;
    }


    void ShowMenu(nint hwnd)
    {
        if (Win32Desktop.ReadCursor() is not { } at) return;
        var m = Native.CreatePopupMenu();
        Native.AppendMenuW(m, Native.MF_STRING, 1, "退出小样");
        Native.SetForegroundWindow(hwnd);                            // 你右键点了它才弹菜单；不这样菜单点外面不会消失
        int cmd = Native.TrackPopupMenu(m, Native.TPM_RETURNCMD | Native.TPM_RIGHTBUTTON | Native.TPM_NONOTIFY, (int)at.X, (int)-at.Y, 0, hwnd, 0);
        Native.DestroyMenu(m);
        if (cmd == 1) Quit();
    }

    public void Dispose()
    {
        Win.Dispose();
        Painter.Dispose();
        Loop.Dispose();
    }
}
