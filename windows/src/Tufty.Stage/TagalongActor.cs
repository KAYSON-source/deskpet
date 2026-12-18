using SkiaSharp;
using Tufty.Core;
using Tufty.Stage.Interop;

namespace Tufty.Stage;

// 鼠标跟班：把 Tagalong（怎么动）画出来（照着 Mac 版 Sources/PetStage/TagalongActor.swift 翻）。
//
// 一个点不到的透明窗口（鼠标直接穿过去），里面是缩小的同一个团子。每帧由舞台驱动：
// 读指针 → Tagalong 走一步 → 把跟班的样子对应到团子现有的动作上 → 画好贴到屏幕上。
// Windows 上挪窗口不贵（桌宠本来就是每帧贴一次），所以窗口只比跟班大一圈、跟着走；说话时窗口把气泡也框进去

/// 指针从哪来：真鼠标，或者自测编好的路线
public interface IPointerSource
{
    /// 这一帧的指针。按了什么只给一次
    PointerInput Read(double now);
    void Interrupt() { }
    /// 不用了
    void Stop();
}

/// 真鼠标：每帧读一次位置和按键状态。只知道按了哪个键，不知道点在哪个程序、点了什么；不装全局钩子、不用权限。
/// 一帧之间按下又松开的那种快速点击，靠系统记的「上次读之后按过」补上
public sealed class SystemPointer : IPointerSource
{
    bool leftWas, rightWas, resync;
    public void Interrupt()
    {
        resync = true;
        lastDown = double.NegativeInfinity;
    }
    double lastDown = double.NegativeInfinity;
    Vec lastDownAt;
    readonly List<PointerClick> pending = [];

    public PointerInput Read(double now)
    {
        var cursor = Win32Desktop.ReadCursor();
        bool swap = Native.GetSystemMetrics(Native.SM_SWAPBUTTON) != 0;      // 左撇子把左右键对调了
        short l = Native.GetAsyncKeyState(swap ? Native.VK_RBUTTON : Native.VK_LBUTTON);
        short r = Native.GetAsyncKeyState(swap ? Native.VK_LBUTTON : Native.VK_RBUTTON);
        return Sample(now, cursor, l, r);
    }

    internal PointerInput Sample(double now, Vec? cursor, short l, short r)
    {
        if (cursor is not { } at)
        {
            Interrupt();
            return PointerInput.Missing;
        }
        bool left = (l & 0x8000) != 0, right = (r & 0x8000) != 0;
        // 丢弃间隔内 GetAsyncKeyState 的低位和仍按住的键，直到全部松开。
        if (resync)
        {
            resync = left || right;
            leftWas = left; rightWas = right;
            return new PointerInput(at);
        }
        pending.Clear();
        if (!leftWas && (left || (l & 1) != 0))
        {
            // 双击：两下离得近、间隔在系统设定的双击时间里
            bool dbl = now - lastDown <= Native.GetDoubleClickTime() / 1000.0
                       && Math.Abs(at.X - lastDownAt.X) <= Native.GetSystemMetrics(Native.SM_CXDOUBLECLK) / 2
                       && Math.Abs(at.Y - lastDownAt.Y) <= Native.GetSystemMetrics(Native.SM_CYDOUBLECLK) / 2;
            pending.Add(dbl ? PointerClick.Double : PointerClick.Single);
            lastDown = dbl ? double.NegativeInfinity : now;
            lastDownAt = at;
        }
        if (!rightWas && (right || (r & 1) != 0)) pending.Add(PointerClick.Right);
        leftWas = left; rightWas = right;
        return new PointerInput(at, pending.ToArray(), left);
    }

    public void Stop() { }
}

public sealed class TagalongActor : IPetWindowEvents, IDisposable
{
    /// 是哪一只的跟班
    public Guid? PetID { get; }
    public readonly Tagalong Motion = new(new Vec(1, 1));
    readonly Stage stage;
    readonly IDesktop desk;
    readonly IPetWindow window;
    IPetLook look;
    readonly Bubble bubble = new();
    readonly List<Particle> particles = [];
    readonly Random fxRng = new();
    IPointerSource pointer;
    /// 这一帧指针尖在哪（气泡要让开箭头）
    Vec? tip;
    bool interrupted;
    void Interrupt()
    {
        interrupted = true;
        tip = null;
        Motion.Interrupt();
        pointer.Interrupt();
    }
    /// 缩小到多少（相对团子原大小 = 桌宠大小 × 跟班大小的系数）
    public double Scale { get; private set; }
    /// 这块屏幕的缩放（一个点几个像素）
    double px = 1;
    /// 气泡那块的原点（桌面坐标，像素）；没在说话时 null
    Vec? bubbleAt;
    double talkUntil = -1, nextParticle, lastSettingsPoll = -1e9;
    PetMode mode = PetMode.Sitting;
    double modeStart;
    readonly double t0;
    readonly double blinkSeed = Random.Shared.NextDouble() * 100;
    /// 最后说的一句话（自测用）
    public string LastSaid { get; private set; } = "";
    /// 系统的「动画效果」关了（减弱动态效果）。自测可以直接设
    public bool? ReduceMotionOverride
    {
        get;
        set
        {
            field = value;
            // 覆盖值需要在下一次动作之前生效，不能等下一次两秒轮询。
            PollSettings(desk.Now, force: true);
        }
    }
    /// 发生的事（App 用来冒气泡；自测记下来）
    public Action<TagEvent>? OnEvent;
    public bool Shown { get; private set; }
    /// 一共冒过几个小 emoji（自测）
    public int ParticlesSpawned { get; private set; }
    public int ParticleCount => particles.Count;

    internal TagalongActor(Stage stage, IDesktop desk, Guid? id, SKImage? head, double scale, IPointerSource? pointer,
                           PetStyle? style = null, Rgb? shirt = null, Rgb? skin = null, SKImage? body = null, FaceFrames? face = null, FaceFrames? bodyFace = null)
    {
        this.stage = stage;
        this.desk = desk;
        PetID = id;
        Scale = scale;
        look = PetLooks.Make(style ?? PetStyle.Hoodie, head, shirt ?? PetLooks.DefaultShirt, skin ?? PetLooks.DefaultSkin, body, face, bodyFace, dango: PetID == null);
        this.pointer = pointer ?? new SystemPointer();
        window = desk.CreateWindow(this);
        window.ClickThrough = true;          // 永远点不到：鼠标直接穿过去
        t0 = desk.Now;
        PollSettings(0, force: true);
    }

    // MARK: 大小、样子

    public void SetScale(double s) => Scale = s;

    /// 换了照片或造型：换一个样子（位置不变）
    Outfit outfit = new();
    /// 戴的东西（和桌面上那只一样）
    public void SetOutfit(Outfit o) { outfit = o; look.Outfit = o; }

    public void SetLook(SKImage? head, PetStyle style, Rgb shirt, Rgb skin, SKImage? body = null, FaceFrames? face = null, FaceFrames? bodyFace = null)
    {
        var old = look;
        look = PetLooks.Make(style, head, shirt, skin, body, face, bodyFace, dango: PetID == null);
        look.Outfit = outfit;
        restHead = default;
        old.Dispose();
    }

    /// 身子的大小（像素）：头 ∪ 身子，左右对称
    /// 站着不动时的头和身子（刚换上样子时量一次）：内置团子的头会跟着呼吸、歪头动，跟班的大小不跟着每帧变
    Box restHead, restBody;

    void UpdateSize()
    {
        if (restHead.Width <= 0) { restHead = look.HeadRect; restBody = look.HitRect; }
        var h = restHead; var b = restBody;
        double minX = Math.Min(h.MinX, b.MinX), maxX = Math.Max(h.MaxX, b.MaxX), maxY = Math.Max(h.MaxY, b.MaxY);
        double u = px * Scale;
        Motion.Size = new Vec(2 * Math.Max(-minX, maxX) * u, maxY * u);
    }

    /// 从这儿出发跑向指针（打开跟班时从桌面上那只的位置出发）
    public void Place(Vec feet)
    {
        px = Screens.At(stage.Ground, feet).Scale;
        UpdateSize();
        Motion.Place(feet, desk.Now);
    }

    public Vec Feet => Motion.Feet;
    /// 身子占的那块（桌面坐标，算上蹦起来的高度）
    public Box BodyRect { get { var b = Motion.Box; return new Box(b.MinX, b.MinY + Motion.Lift, b.MaxX, b.MaxY + Motion.Lift); } }

    // MARK: 出现 / 收起

    public void Show()
    {
        if (Shown) return;
        Shown = true;
        window.Show();
        window.Raise();          // 在桌宠们上面
    }

    public void Hide()
    {
        Interrupt();
        if (!Shown) return;
        Shown = false;
        Hush();
        window.Hide();
    }

    /// 换一个指针来源（自测用编好的路线）
    public void UsePointer(IPointerSource p)
    {
        pointer.Stop();
        pointer = p;
    }

    // MARK: 每帧

    /// 停着、不动、不做动作（舞台降帧率用）
    public bool IsCalm => Motion.Pose.IsResting() && Motion.Action == null && Motion.Lift == 0 && !bubble.Animating;

    public nint WindowHandle => window.Handle;
    public Box WindowFrame => window.Frame;
    public bool WindowVisible => window.Visible;
    public bool ClickThrough => window.ClickThrough;
    public SKImage? Snapshot() => window.Snapshot();

    internal void Update(double dt, double now, IReadOnlyList<ScreenInfo> ground)
    {
        PollSettings(now);
        var input = pointer.Read(now);
        if (!input.Valid || RecallTarget.PointerScreen(ground, input.Location) is not { } screen)
        {
            Interrupt();
            return;
        }
        if (interrupted)
        {
            interrupted = input.ButtonDown;
            input = new PointerInput(input.Location);
        }
        tip = input.Location;
        // 长度按指针所在那块屏幕的缩放算（跨屏幕时跟着变）
        px = screen.Scale;
        Motion.Unit = px;
        Motion.CursorSize = new Vec(17 * px * cursorK, 24 * px * cursorK);
        UpdateSize();
        var events = Motion.Step(dt, now, input, ground.Select(s => s.Visible).ToList(), screen.Visible);
        foreach (var e in events) React(e, now);
        bubble.Tick(desk.Now, dt);
        foreach (var p in particles) p.Age += dt;
        particles.RemoveAll(p => p.Age > p.Delay + p.Duration);
        Render(now, ground);
    }

    /// 指针调大了几倍（设置 → 辅助功能 → 鼠标指针和触控 → 大小）
    double cursorK = 1;

    /// 动画效果、指针大小：两秒看一次（很少改，没必要每帧读）
    void PollSettings(double now, bool force = false)
    {
        if (!force && now - lastSettingsPoll <= 2) return;
        lastSettingsPoll = now;
        Motion.ReduceMotion = ReduceMotionOverride ?? !Native.ClientAreaAnimation();
        cursorK = Math.Clamp(Native.CursorBaseSize() / 32.0, 1, 8);
    }

    // MARK: 说话

    /// 冒个气泡。字号和桌面上的一样（跟班缩小了，字不缩）
    public void Say(string s, double duration = 2.8)
    {
        LastSaid = s;
        double now = desk.Now;
        talkUntil = now + Math.Min(duration * 0.6, 0.4 + 0.11 * SwiftText.Count(s));
        // 气泡摆在头顶，靠离指针远的那边对齐：箭头在左上，气泡的左边不越过跟班身子的左边
        double half = Motion.Size.X / px / 2;
        const double far = 1e4;
        var (lo, hi) = Motion.Side.X > 0 ? (-Math.Min(half, 22), far) : (-far, Math.Min(half, 22));
        bubble.Show(s, 0, Motion.Size.Y / px * 0.9, now, now + duration, lo, hi, far);
        bubbleAt = null;
    }

    /// 收起气泡
    public void Hush() => bubble.Hide();

    /// 正在说的这句（气泡看得见时）
    public string? BubbleText => bubble.Showing ? bubble.Text : null;

    /// 气泡在屏幕上的位置（桌面坐标）；没在说话时 null（自测用）
    public Box? BubbleFrame => bubble.Visible && bubbleAt is { } o ? BubbleBox(o) : null;

    Box BubbleBox(Vec o)
    {
        var f = bubble.Frame;
        return new Box(o.X + f.Left * px, o.Y + f.Top * px, o.X + f.Right * px, o.Y + f.Bottom * px);
    }

    /// 气泡跟着跟班走，出不了屏幕，也不压着箭头
    void PlaceBubble(IReadOnlyList<ScreenInfo> ground)
    {
        if (!bubble.Visible) { bubbleAt = null; return; }
        var f = bubble.Frame;
        double fMinX = f.Left * px, fMaxX = f.Right * px, fMaxY = f.Bottom * px, fMinY = f.Top * px;
        var p = new Vec(Motion.Feet.X, Motion.Feet.Y + Motion.Lift * 0.5);
        var area = Screens.At(ground, Motion.Feet).Visible;
        Vec Clamp(Vec q) => new(Math.Min(Math.Max(q.X, area.MinX + 2 - fMinX), area.MaxX - 2 - fMaxX), Math.Min(q.Y, area.MaxY - 2 - fMaxY));
        p = Clamp(p);
        // 别压着箭头：先往离指针远的那边让，让不开（贴着屏幕边）再往上挪
        if (tip is { } t)
        {
            var c = Motion.CursorSize;
            var arrow = new Box(t.X, t.Y - c.Y, t.X + c.X, t.Y).Inset(-6 * px, -6 * px);
            var b = new Box(p.X + fMinX, p.Y + fMinY, p.X + fMaxX, p.Y + fMaxY);
            if (b.Intersect(arrow) != null)
            {
                p = p with { X = p.X + (Motion.Side.X > 0 ? arrow.MaxX - b.MinX : arrow.MinX - b.MaxX) };
                p = Clamp(p);
                b = new Box(p.X + fMinX, p.Y + fMinY, p.X + fMaxX, p.Y + fMaxY);
                if (b.Intersect(arrow) != null) p = Clamp(p with { Y = p.Y + arrow.MaxY - b.MinY });
            }
        }
        bubbleAt = p;
    }

    /// 头顶冒几个小 emoji（桌面上那只的「爱心」「汗」这些，跟班期间冒在跟班头上）
    public void Puff(string s, int count, double size, double rise) => Burst(s, count, size, rise * 0.6);

    // MARK: 画

    void React(TagEvent e, double now)
    {
        switch (e)
        {
            case TagEvent.Dizzy: Burst("💫", 2, 22, 14); break;
            case TagEvent.Woke: Burst("❗", 1, 24, 22); break;
            case TagEvent.Yawned: Burst("🥱", 1, 22, 18); break;
            case TagEvent.FellAsleep: nextParticle = now + 0.6; break;
            case TagEvent.Teleported: Burst("💨", 2, 24, 6); break;
        }
        OnEvent?.Invoke(e);
    }

    /// 冒的小 emoji 放大多少（缩小后的跟班配原大小的 emoji 太小，看不见）
    double ParticleScale => Math.Max(1, Scale * 1.8);

    sealed record Particle(SKImage Image, Vec At, double Size, double Rise, double Dx, double Duration, double Delay)
    {
        public double Age;
    }

    /// 头顶冒几个小 emoji（大小按缩小后的算，再稍微放大一点，不然太小看不见）
    void Burst(string s, int count, double size, double rise)
    {
        double k = ParticleScale * px;
        double top = Motion.Feet.Y + Motion.Size.Y + Motion.Lift;
        var img = Emoji.Image(s, 96);
        for (int i = 0; i < count; i++)
        {
            var at = new Vec(Motion.Feet.X + (fxRng.NextDouble() * 36 - 18) * k, top + (fxRng.NextDouble() * 10 - 6) * k);
            particles.Add(new Particle(img, at, size * k, rise * k, (fxRng.NextDouble() * 24 - 12) * k, 1.1, i * 0.12));
            ParticlesSpawned++;
        }
    }

    /// 跟班的样子对应到团子现有的动作上
    (PetMode mode, double rot, double flip) Pose(double t)
    {
        var m = Motion;
        var md = m.Pose switch
        {
            TagPose.Run or TagPose.Dash or TagPose.Carry => PetMode.Walking,
            TagPose.Stand or TagPose.Dizzy => PetMode.Idle,
            TagPose.Sit => PetMode.Sitting,
            TagPose.Lie => PetMode.Lying,
            _ => PetMode.Sleeping,
        };
        double rot = 0, flip = 1;
        if (m.Action is { } a)
        {
            double p = m.ActionProgress;
            switch (a)
            {
                case TagAction.Hop: md = PetMode.Happy; break;
                case TagAction.Spin:
                    md = PetMode.Happy;
                    flip = Math.Cos(2 * Math.PI * p);                  // 转一圈：正面 → 侧面 → 背面 → 回来
                    if (Math.Abs(flip) < 0.08) flip = flip < 0 ? -0.08 : 0.08;
                    break;
                case TagAction.Tilt: rot = -m.Facing * 0.3 * Math.Sin(Math.PI * p); break;
                case TagAction.Startle: md = PetMode.Excited; break;
            }
        }
        if (m.Pose == TagPose.Dizzy && !m.ReduceMotion) rot = 0.2 * Math.Sin(t * 8);
        return (md, rot, flip);
    }

    /// 窗口在哪（Windows 屏幕坐标）、多大
    int winLeft, winTop;

    void Render(double now, IReadOnlyList<ScreenInfo> ground)
    {
        if (!Shown) return;
        var m = Motion;
        double t = now - t0;
        var (md, rot, flip) = Pose(t);
        if (md != mode) { mode = md; modeStart = now; }
        PlaceBubble(ground);

        // 睡着一直冒 Zzz
        if (now >= nextParticle)
        {
            if (m.Pose == TagPose.Sleep) { Burst("💤", 1, 22, 30); nextParticle = now + 2.4; }
            else nextParticle = now + 0.2;
        }

        // 窗口框住：跟班自己（含蹦起来、头顶冒的东西）、气泡、飘着的 emoji
        double s = Scale;
        double cw = Math.Max(PetActor.WinW * s, 120) * px, ch = (PetActor.WinH * s + 60) * px, feetY = PetActor.FeetY * s * px;
        var box = Box.FromXYWH(m.Feet.X - cw / 2, m.Feet.Y - feetY, cw, ch);
        if (bubbleAt is { } o) box = Union(box, BubbleBox(o));
        foreach (var p in particles) box = Union(box, new Box(p.At.X - p.Size + Math.Min(0, p.Dx), p.At.Y - p.Size, p.At.X + p.Size + Math.Max(0, p.Dx), p.At.Y + p.Rise + p.Size));
        // 大小取 32 像素的整数倍：气泡出来、收起时不用每帧重新建画布
        int w = (int)Math.Ceiling(box.Width / 32) * 32, h = (int)Math.Ceiling(box.Height / 32) * 32;
        winLeft = (int)Math.Floor(box.MidX - w / 2.0);
        winTop = (int)Math.Floor(-box.MidY - h / 2.0);
        var c = window.BeginFrame(w, h);
        SKPoint C(Vec v) => new((float)(v.X - winLeft), (float)(-v.Y - winTop));

        // 影子：蹦得越高越小越淡
        double hgt = Math.Max(1, m.Size.Y);
        double k = Math.Max(0.3, 1 - m.Lift / hgt * 2);
        {
            var f = C(m.Feet);
            float sw = (float)(84 * s * px * k), sh = (float)(16 * s * px * k);
            using var shader = SKShader.CreateRadialGradient(new SKPoint(0, 0), 1, [new SKColor(0, 0, 0, (byte)(51 * k)), SKColors.Transparent], SKShaderTileMode.Clamp);
            using var paint = new SKPaint { IsAntialias = true, Shader = shader };
            c.Save(); c.Translate(f.X, f.Y); c.Scale(sw / 2, sh / 2); c.DrawCircle(0, 0, 1, paint); c.Restore();
        }

        // 团子：转圈、歪头、晕的时候整个转（绕脚底），蹦起来往上挪
        var feet = C(new Vec(m.Feet.X, m.Feet.Y + m.Lift));
        c.Save();
        c.Translate(feet.X, feet.Y);
        c.RotateRadians((float)-rot);
        c.Scale((float)flip, 1);
        c.Translate(-feet.X, -feet.Y);
        var rig = new RigState { T = t, Mode = md, ModeTime = now - modeStart, WalkPhase = m.RunPhase, Facing = m.Facing, Squash = 1,
                               Talking = now < talkUntil, BlinkSeed = blinkSeed };
        look.Draw(c, feet, px * s, rig);
        double ps = ParticleScale;
        if (m.Pose == TagPose.Carry)
        {
            // 帮忙搬：头顶顶着个小纸箱，跟着步子一颠一颠
            bool calm = m.ReduceMotion;
            double box26 = 26 * ps * px;
            double bob = calm ? 0 : Math.Abs(Math.Sin(m.RunPhase)) * 2 * px;
            double y = m.Size.Y + box26 * 0.32 - 4 * px + bob;
            c.Save();
            c.Translate(feet.X, feet.Y - (float)y);
            c.RotateRadians((float)(calm ? 0 : -0.06 * Math.Sin(m.RunPhase)));
            DrawEmoji(c, "📦", 0, 0, box26, 1);
            c.Restore();
        }
        if (m.Pose == TagPose.Dizzy)
        {
            // 晕了：三颗星星绕着头转（关了动画效果就停在头顶）
            double r = Math.Max(18 * px, m.Size.X * 0.42);
            double cy = m.Size.Y * 0.95;
            for (int i = 0; i < 3; i++)
            {
                double a = 2 * Math.PI * (i / 3.0 + (m.ReduceMotion ? 0 : t / 1.1));
                DrawEmoji(c, "⭐", feet.X + (float)(r * Math.Cos(a)), feet.Y - (float)(cy + r * 0.3 * Math.Sin(a)), 13 * ps * px, 1);
            }
        }
        c.Restore();

        // 飘起来的 emoji
        foreach (var p in particles)
        {
            double tt = p.Age - p.Delay;
            if (tt < 0) continue;
            double q = Math.Min(1, tt / p.Duration);
            double ease = 1 - (1 - q) * (1 - q);
            double alpha = q < 0.15 ? q / 0.15 : q < 0.6 ? 1 : 1 - (q - 0.6) / 0.4;
            var at = C(new Vec(p.At.X + p.Dx * ease, p.At.Y + p.Rise * ease));
            DrawEmoji(c, p.Image, at.X, at.Y, p.Size, alpha);
        }

        // 气泡：Bubble 按「点、y 朝上」画
        if (bubbleAt is { } bo)
        {
            var at = C(bo);
            c.Save();
            c.Translate(at.X, at.Y);
            c.Scale((float)px, (float)-px);
            bubble.Draw(c);
            c.Restore();
        }
        window.Present(winLeft, winTop);
    }

    static Box Union(Box a, Box b) => new(Math.Min(a.MinX, b.MinX), Math.Min(a.MinY, b.MinY), Math.Max(a.MaxX, b.MaxX), Math.Max(a.MaxY, b.MaxY));

    static void DrawEmoji(SKCanvas c, string e, float x, float y, double size, double alpha) => DrawEmoji(c, Emoji.Image(e, 96), x, y, size, alpha);

    static void DrawEmoji(SKCanvas c, SKImage img, float x, float y, double size, double alpha)
    {
        float s = (float)size;
        using var paint = new SKPaint { Color = SKColors.White.WithAlpha((byte)(Math.Clamp(alpha, 0, 1) * 255)) };
        c.DrawImage(img, SKRect.Create(x - s / 2, y - s / 2, s, s), new SKSamplingOptions(SKFilterMode.Linear), paint);
    }

    // 点不到：这些不会来（窗口一直点得穿）
    void IPetWindowEvents.MouseDown(Vec at) { }
    void IPetWindowEvents.MouseMoved(Vec at) { }
    void IPetWindowEvents.MouseUp(Vec at) { }
    void IPetWindowEvents.MouseLost() { }
    void IPetWindowEvents.RightClick(Vec at) { }
    void IPetWindowEvents.DoubleClick(Vec at) { }

    /// 不用了：收起窗口
    public void Dispose()
    {
        Hide();
        pointer.Stop();
        window.Dispose();
        look.Dispose();
        bubble.Dispose();
    }
}
