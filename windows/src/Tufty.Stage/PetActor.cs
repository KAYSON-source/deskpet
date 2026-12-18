using SkiaSharp;
using Tufty.Core;

namespace Tufty.Stage;

/// 一只桌宠在桌面上的「组装件」：把大脑（PetBrain）、身体（PetBody）、外表和窗口连起来。由 Stage 创建和驱动。
/// 照着 Mac 版 Sources/PetStage/PetController.swift 翻的。
///
/// 每帧：读鼠标 → 大脑决定想干什么 → 身体按状态移动 → 身体的反馈交回大脑 → 画出来。
/// 这里只做「读系统状态」和「执行效果」，行为逻辑都在 PetBrain / PetBody 里。
/// 当鼠标跟班时（TagalongActor）：桌面上的窗口收起来，大脑照常走，说的话、冒的 emoji 都到跟班那边
public sealed class PetActor : IPetWindowEvents, IFileDrops, IDisposable
{
    /// 桌宠窗口的大小和脚底的位置（点）：窗口跟着桌宠移动，只比桌宠本身大一圈（留给气泡和特效）。和 Mac 的 K 一样
    public const double WinW = 320, WinH = 330, FeetY = 44;

    readonly Stage stage;
    readonly IDesktop desk;
    readonly IPetWindow window;
    IPetLook look;
    Rgb shirt = PetLooks.DefaultShirt, skin = PetLooks.DefaultSkin;
    /// 抠好的全身（纸片人用）；归调用的人管
    SKImage? bodyImage;
    public SKImage? BodyImage => bodyImage;
    /// 头、全身照的表情图（眨眼、张嘴）；没找到脸就没有
    FaceFrames? face, bodyFace;
    public FaceFrames? Face => face;
    public FaceFrames? BodyFace => bodyFace;
    /// 有表情图时上一帧画的是第几张（自测看）
    public int? FaceShown => look.FaceShown;
    /// 是内置团子（C 版画出来的）；照片桌宠是 false
    public bool IsDango => look is DangoLook;
    /// 内置团子上一帧是哪种表情（自测看）；照片桌宠 null
    public DangoFace? DangoFaceShown => (look as DangoLook)?.Face;
    SKImage? headImage;
    readonly PetBrain brain = new();
    readonly PetBody body = new();
    RubDetector rub = new();
    readonly Bubble bubble = new();
    readonly List<Particle> particles = [];
    readonly PetRandom voiceRng = new();
    readonly Random fxRng = new();
    /// 眨眼节奏错开量：几只不会同时眨眼
    readonly double blinkSeed = Random.Shared.NextDouble() * 100;
    /// 鼠标在它附近（要摸头、要拖了）：这时保持满帧率，手感不打折
    bool mouseNear;
    PointerLook gaze;
    /// 说话时嘴动到什么时候（气泡刚冒出来那一会儿）
    double talkUntil = -1;
    ScreenInfo? dockScreen;

    static int nextSerial;
    /// 舞台上的编号（几只之间的规则用：谁和谁打过招呼）。上场时定下，不会变
    internal readonly int Serial = Interlocked.Increment(ref nextSerial);
    /// 对应的桌宠档案；null = 没上传照片时的默认团子
    public Guid? PetID { get; }
    public string Name;
    public PetStyle Style { get; private set; }

    // 舞台每帧按几只之间的规则填（见 Social）
    /// 分给它的那份食物（两只各吃各的；不够分时去抢最近的）
    internal FoodItem? TargetFood;
    /// 有同伴和它抢同一份
    internal bool Racing;
    /// 附近有同伴在睡觉：挨着睡的位置
    internal double? SleepSpot;
    /// 你离开了：先等同伴睡下
    internal bool WaitForBuddy;
    /// 最后说的一句话（自测用）
    public string LastSaid { get; private set; } = "";
    readonly Queue<string> recentSaid = new();
    /// 最近说的几句（自测用：它自己闲聊一句也不会把要找的那句盖掉）
    public IReadOnlyCollection<string> RecentSaid => recentSaid;

    public PetMode Mode => brain.Mode;
    public double Hunger => brain.Hunger;
    public PetStats Stats { get => brain.Stats; set => brain.Stats = value; }
    public bool IsHidden => brain.IsHidden;
    /// 整个从桌面上隐藏了（托盘「隐藏桌宠」）。和「躲到边上」不同：一点都不露，也不动、不说话
    public bool IsConcealed { get; private set; }
    public bool AutoHide { get => brain.AutoHide; set => brain.AutoHide = value; }
    ReminderFrequency reminders = ReminderFrequency.Normal;
    /// 提醒频率：饿了多久念叨一次
    public ReminderFrequency Reminders
    {
        get => reminders;
        set { reminders = value; brain.HungerNagInterval = value.HungerInterval(); }
    }
    public PetPersonality Personality { get => brain.Personality; set => brain.Personality = value; }
    /// 人设：口头禅、称呼混进它说的话里
    public PetPersona Persona = new();
    /// 桌宠大小（1 = 标准）
    public double Scale { get; private set; } = 1;

    internal PetActor(Stage stage, IDesktop desk, Guid? id, string name, SKImage? head, PetStyle style, Rgb? shirt = null, Rgb? skin = null, SKImage? body = null, FaceFrames? face = null, FaceFrames? bodyFace = null)
    {
        bodyImage = body;
        this.face = face; this.bodyFace = bodyFace;
        if (shirt is { } sh) this.shirt = sh;
        if (skin is { } sk) this.skin = sk;
        this.stage = stage;
        this.desk = desk;
        PetID = id;
        Name = name;
        Style = style;
        headImage = head;
        look = PetLooks.Make(style, head, this.shirt, this.skin, body, face, bodyFace, dango: PetID == null);
        look.Outfit = outfit;
        window = desk.CreateWindow(this);
    }

    // MARK: 上场 / 下场

    internal void Start(Vec p)
    {
        gaze = default;
        body.Place(p, ScreenAt(p));
        brain.Start();
        if (!IsConcealed && !IsFollowing) window.Show();
        Render();
    }

    // MARK: 鼠标跟班

    /// 正在当鼠标跟班：桌面上的窗口收起来，大脑照常走（会饿、会念叨），说的话冒在跟班旁边
    public bool IsFollowing { get; private set; }
    /// 跟班（当跟班时舞台给的）
    TagalongActor? tagalong;

    /// 去当跟班：拿走桌面上的窗口。拖着的时候先松手
    internal void StartFollowing(TagalongActor t)
    {
        if (brain.Mode == PetMode.Dragging) CancelDrag();
        tagalong = t;
        IsFollowing = true;
        bubble.Hide();
        particles.Clear();
        window.Hide();
    }

    /// 不当跟班了：从 p（跟班所在的地方）掉回桌面
    internal void StopFollowing(Vec p)
    {
        if (!IsFollowing) return;
        tagalong?.Hush();
        tagalong = null;
        IsFollowing = false;
        dockScreen = null;
        Recall(p);
        Render();
        if (!IsConcealed) window.Show();
    }

    /// 跟班期间直接喂（跟班摸不到、食物也掉不到它旁边）：算亲手喂
    internal void FeedDirectly()
    {
        brain.Interacted();
        brain.Ate(true, null);
        Flush();
    }

    /// 当跟班、桌面上又没别的桌宠时：状态悄悄记下，再在指针旁边说一声
    internal void Notice(Happening h, Cue cue)
    {
        if (h.IsState) { brain.Perform(h, cue with { Quiet = true }); Flush(); }
        if (cue.Quiet || h.TagalongLine is not { } s) return;
        Say(s, 3.2, flavored: false);
    }

    /// 当跟班时的一帧：大脑照常走（饿、念叨、困了），身子在看不见的地方照常走（大脑想去哪儿都走得到，不会卡住），
    /// 不读鼠标（窗口收起来了，不能摸），不画
    void FollowTick(double dt, double now)
    {
        var screen = CurrentScreen();
        var vf = screen.Visible;
        // 跟着你就算在陪它玩（不会自己跑去躲边，饿了照样念叨）
        brain.Tick(new BrainInput(dt)
        {
            FeetX = body.Feet.X,
            Area = new RectD(vf.MinX, vf.MinY, vf.Width, vf.Height),
            MouseOverPet = true,
        });
        Flush();
        var events = body.Step(dt, now, brain.Mode, brain.Goal, screen, ShapePx, brain.WalkSpeed, null, brain.WantsReveal, [], null);
        foreach (var e in events) if (e is not BodyEvent.ReachedFood) brain.Handle(e);
        Flush();
    }

    /// 隐藏：拿走窗口，属性停在这一刻（之后按离线补算）
    internal void Conceal()
    {
        if (IsConcealed) return;
        if (brain.Mode == PetMode.Dragging) CancelDrag();   // 拖着的时候被隐藏：先松手
        IsConcealed = true;
        bubble.Hide();
        window.Hide();
        brain.Stats.UpdatedAt = desk.Clock;
    }

    /// 重新出现：补算隐藏期间的饥饿；躲在边上的也出来
    internal void Unconceal()
    {
        if (!IsConcealed) return;
        IsConcealed = false;
        brain.Stats = brain.Stats.CaughtUp(desk.Clock);
        bubble.Hide();
        brain.Interacted();
        Flush();
        if (IsFollowing) return;
        Render();
        window.Show();
    }

    internal void Stop()
    {
        bubble.Hide();
        window.Hide();
    }

    /// 窗口现在在哪（桌面坐标）
    public Box WindowFrame => window.Frame;
    public nint WindowHandle => window.Handle;
    public bool WindowVisible => window.Visible;
    /// 窗口现在这一帧的图（自测出图用）
    public SKImage? Snapshot() => window.Snapshot();

    // MARK: 自测用
    public Vec Feet => body.Feet;
    public double Facing => body.Facing;
    /// 站在哪个窗口上（null = 地上或空中）
    public nint? PerchWindow => body.StandingOn;
    public bool IsPerched => body.Perch != null;
    public void Force(PetMode m, double duration = 30, double? walkTo = null)
    {
        brain.Force(m, duration, walkTo is double x ? new WalkGoal.Wander(x) : null);
        Flush();
    }
    /// 往附近的窗口顶上跳；附近没有跳得上去的就返回 false
    public bool JumpUp(IReadOnlyList<Platform> platforms)
    {
        if (body.JumpTarget(platforms, CurrentScreen()) is not { } t) return false;
        brain.Force(PetMode.Falling);
        body.Jump(t);
        return true;
    }
    /// 大脑以为你离开了电脑
    public bool UserAway => brain.UserAway;
    /// 挨着同伴睡着的
    public bool IsSnuggling => brain.Snuggling;
    /// 正在说的这句（气泡看得见时）
    public string? BubbleText => bubble.Showing ? bubble.Text : null;
    /// 自测：相当于你点了它一下（直接调大脑，不模拟鼠标）
    public void TestPoke() { brain.BeginDrag(); brain.Released(new ReleaseOutcome.Poke()); Flush(); }

    /// 电脑睡了：属性停在这一刻（醒来后按离线补算）
    internal void FreezeStats() => brain.Stats.UpdatedAt = desk.Clock;
    /// 电脑醒了：补算睡着那段时间
    internal void CatchUpStats() => brain.Stats = brain.Stats.CaughtUp(desk.Clock);

    /// 屏幕布局变了。窗口已经看不见（那块屏幕被拔了）就回到 home；躲边用的屏幕换成窗口现在所在的那块
    internal void ScreensChanged(bool stillVisible, Vec home)
    {
        if (!stillVisible)
        {
            dockScreen = null;
            Recall(home);
            return;
        }
        if (dockScreen != null)
        {
            var f = window.Frame;
            dockScreen = stage.Ground.MaxBy(s => s.Frame.Intersect(f) is { } i ? i.Width * i.Height : 0);
        }
    }

    // MARK: 公开操作（菜单调用）

    public Rgb Shirt => shirt;
    public Rgb Skin => skin;

    /// 头像（默认团子没有）
    public SKImage? Head => headImage;

    /// 换头像（换了照片）
    public void SetHead(SKImage? head)
    {
        SetLook(head, shirt, skin);
    }

    /// 换照片（头和从照片里取的颜色）
    public void SetLook(SKImage? head, Rgb shirt, Rgb skin, SKImage? body = null, FaceFrames? face = null, FaceFrames? bodyFace = null)
    {
        var old = look;
        headImage = head;
        bodyImage = body;
        this.face = face; this.bodyFace = bodyFace;
        this.shirt = shirt; this.skin = skin;
        look = PetLooks.Make(Style, head, shirt, skin, body, face, bodyFace, dango: PetID == null);
        look.Outfit = outfit;
        old.Dispose();
        tagalong?.SetLook(head, Style, shirt, skin, body, face, bodyFace);
    }

    public void SetStyle(PetStyle s)
    {
        if (s == Style) return;
        Style = s;
        var old = look;
        look = PetLooks.Make(s, headImage, shirt, skin, bodyImage, face, bodyFace, dango: PetID == null);
        look.Outfit = outfit;
        old.Dispose();
        tagalong?.SetLook(headImage, s, shirt, skin, bodyImage, face, bodyFace);
        body.Impulse(-3);
    }

    /// 设置页拖「桌宠大小」：马上变，脚底位置不动
    public void SetScale(double s)
    {
        double v = PetSize.Clamp(s);
        if (v == Scale) return;
        Scale = v;
        body.SetPetSize(v, CurrentScreen());
        bubble.Hide();
        Render();
    }

    public void Celebrate() { brain.Celebrate(); Flush(); }
    /// 当跟班时这两样不做（桌面上看不见它；鼠标停久了跟班自己会睡）
    public void ToggleSleep() { if (IsFollowing) return; brain.ToggleSleep(); Flush(); }
    public void ToggleHide() { if (IsFollowing) return; brain.ToggleHide(); Flush(); }
    public void NoteInteraction() { brain.Interacted(); Flush(); }

    /// 电脑上发生了什么（来自 EventBus）
    public void Handle(PetEvent e) { brain.React(e); Flush(); }
    /// 舞台派给它的一件事
    public void Perform(Happening h, Cue cue) { brain.Perform(h, cue); Flush(); }
    /// 某项联动关掉了：收起它带来的道具和状态
    internal void Forget(PetLink l) => brain.Forget(l);
    /// 免打扰：自己不主动说话
    internal bool Quiet { get => brain.Quiet; set => brain.Quiet = value; }
    /// 能被派去做反应：在桌面上、没被你拎着
    internal bool CanReact => !IsConcealed && !IsFollowing && brain.Mode != PetMode.Dragging;
    internal bool IsAwake => brain.Mode != PetMode.Sleeping;
    public PetBrain.Activity? Activity => brain.CurrentActivity;
    public Prop? Prop => brain.Prop;
    /// 戴的东西（Mac PetController.outfit）
    Outfit outfit = new();
    public Outfit Outfit => outfit;
    /// 上一帧真的戴上了的（自测用）
    public Outfit OutfitShown => look.OutfitShown;

    /// 换装扮：马上戴上（跟班那只也换）
    public void SetOutfit(Outfit o)
    {
        outfit = new Outfit(o.Hat, o.Glasses, o.Neck);
        look.Outfit = outfit;
        tagalong?.SetOutfit(outfit);
    }
    /// 道具图层（Mac PropLayers）
    readonly PropLayer props = new();
    /// 正在画出来的道具（自测用；姿势拿不住时是 null）
    public Prop? PropShown => props.Shown;
    public bool IsHot => brain.Hot;
    public bool IsLowPower => brain.LowPower;
    public bool IsFetching => brain.IsFetching;

    public void Recall(Vec p)
    {
        if (IsFollowing) return;
        gaze = default;
        var screen = Screens.AtFeet(stage.Ground, p);
        if (look is PaperLook paper)
        {
            // 通用召回点已选好目标屏，仅在完整纸片与帽尖将越过上缘时下移。
            var area = screen.Visible;
            double ceiling = area.MaxY - paper.FallingHeight() * Scale * screen.Scale;
            if (p.Y > ceiling) p = new Vec(p.X, Math.Max(area.MinY, ceiling));
        }
        body.Place(p, screen);
        brain.Recall();
        Flush();
    }

    /// 要紧的一句（当跟班时的招呼之类）：这段时间里大脑自己的闲话不盖掉它
    double heldUntil;
    bool Holding => desk.Now < heldUntil;
    public void SayImportant(string s, double duration, bool flavored = false)
    {
        Say(s, duration, flavored);
        heldUntil = desk.Now + duration;
    }

    /// - flavored：混进口头禅、称呼（模型写好的话、你自己打的字不混）
    public void Say(string s, double duration = 2.8, bool flavored = true)
    {
        if (flavored) s = PersonaFlavor.Apply(s, Persona, voiceRng);
        LastSaid = s;
        recentSaid.Enqueue(s);
        while (recentSaid.Count > 6) recentSaid.Dequeue();
        if (IsFollowing) { tagalong?.Say(s, duration); return; }
        // 气泡只放在屏幕内可见的那部分窗口里（躲边时窗口有一半在屏幕外）
        var vf = CurrentScreen().Visible;
        double px = body.Px, w = WinPoints.W;
        double ox = (body.Feet.X - w * px / 2) / px;       // 窗口左边（点）
        double visMin = Math.Max(0, vf.MinX / px - ox), visMax = Math.Min(w, vf.MaxX / px - ox);
        double anchor = Math.Min(Math.Max(w / 2, visMin + 45), visMax - 45);
        talkUntil = brain.T + Math.Min(duration * 0.6, 0.4 + 0.11 * SwiftText.Count(s));
        var head = look.HeadRect;
        bubble.Show(s, anchor, FeetY + head.MaxY * Scale, desk.Now, desk.Now + duration, visMin, visMax, WinPoints.H);
    }

    /// 台词本（App 按设置装上；null = 用内置台词）
    public LineBook? LineBook { get => brain.LineBook; set => brain.LineBook = value; }
    public bool BookDetails { get => brain.BookDetails; set => brain.BookDetails = value; }

    /// 收起气泡（比如「…」等到一半出错了）
    public void Hush() { bubble.Hide(); tagalong?.Hush(); heldUntil = 0; }

    // MARK: 聊天

    /// 聊天框开着：站着听你说，大脑自己想说的话先不说（气泡留给聊天）
    public bool Chatting { get; private set; }

    public void Listen(bool on)
    {
        if (on == Chatting) return;
        if (on) brain.StartListening(); else brain.StopListening();
        Flush();
        Chatting = on;
    }

    /// 身体在屏幕上占的地方（头 + 身子），聊天框摆在它旁边
    public Box BodyFrame
    {
        get
        {
            if (IsFollowing && tagalong != null) return tagalong.BodyRect;
            var s = ShapePx;
            return new Box(body.Feet.X + s.MinX, body.Feet.Y + s.MinY, body.Feet.X + s.MaxX, body.Feet.Y + s.MaxY);
        }
    }

    /// 在它旁边找个地方掉食物（先让它从躲着的地方出来）
    internal Vec FoodDropPoint()
    {
        brain.Interacted();
        Flush();
        var vf = CurrentScreen().Visible;
        double px = body.Px;
        var feet = body.Feet;
        double side = fxRng.Next(2) == 0 ? 1 : -1;
        double x = feet.X + side * (120 + fxRng.NextDouble() * 100) * px;
        if (x < vf.MinX + 40 * px || x > vf.MaxX - 40 * px) x = feet.X - side * 170 * px;
        x = Math.Clamp(x, vf.MinX + 60 * px, vf.MaxX - 60 * px);
        return new Vec(x, Math.Min(vf.MaxY - 60 * px, feet.Y + 260 * px));
    }

    /// 看到有吃的了
    internal void NoticeFood() { brain.FoodSpawned(); Flush(); }

    // MARK: 每帧

    /// - platforms：能站的窗口顶边（「在窗口上玩」关掉时为空）
    internal void Update(double dt, double now, IReadOnlyList<Platform> platforms, Func<nint, Box?>? frameOf)
    {
        if (IsConcealed) return;
        if (IsFollowing) { FollowTick(dt, now); return; }
        var mouse = desk.Cursor;
        bool valid = RecallTarget.PointerScreen(stage.Ground, mouse) != null;
        bool over = valid && UpdateMouse(mouse.GetValueOrDefault(), dt);
        if (!valid)
        {
            mouseNear = false;
            window.ClickThrough = brain.Mode != PetMode.Dragging;
            rub.Update(default, false, dt);
        }

        var screen = CurrentScreen();
        var vf = screen.Visible;
        var food = Food();
        brain.Tick(new BrainInput(dt)
        {
            FeetX = body.Feet.X,
            Area = new RectD(vf.MinX, vf.MinY, vf.Width, vf.Height),
            FoodAvailable = food != null,
            MouseOverPet = over,
            MouseNearPet = valid && brain.Mode == PetMode.Docked && MouseNearDocked(mouse.GetValueOrDefault()),
            Span = body.Perch is { } p ? (p.MinX, p.MaxX) : null,
            JumpTarget = brain.Mode == PetMode.Idle && body.JumpTarget(platforms, screen) is { } jt ? new PointD(jt.X, jt.Y) : null,
            SleepSpot = SleepSpot,
            Racing = Racing,
            WaitForBuddy = WaitForBuddy,
        });
        Flush();

        screen = CurrentScreen();
        food = Food();
        var events = body.Step(dt, now, brain.Mode, brain.Goal, screen, ShapePx, brain.WalkSpeed, food?.Pos.X,
                               brain.WantsReveal, platforms, frameOf);
        foreach (var e in events)
        {
            if (e is BodyEvent.ReachedFood && Food() is { } f) Eat(f);
            else brain.Handle(e);
        }
        Flush();
        bubble.Tick(desk.Now, dt);
        TickParticles(dt);
        if (brain.Mode is PetMode.Idle or PetMode.Sitting or PetMode.Walking && Rig.Holding == null)
        {
            var head = HeadPx;
            var pos = mouse.GetValueOrDefault();
            gaze.Sample((pos.X - Feet.X - head.MidX) / body.Unit,
                        (pos.Y - Feet.Y - head.MidY) / body.Unit, dt, valid && mouseNear);
        }
        else gaze = default;
        Render();
    }

    /// 执行大脑攒下的效果
    void Flush()
    {
        foreach (var e in brain.Drain())
        {
            switch (e)
            {
                case PetEffect.Say s: if (!Chatting && !Holding) Say(s.Text, s.Duration); break;
                case PetEffect.SayAsIs s: if (!Chatting && !Holding) Say(s.Text, s.Duration, flavored: false); break;
                case PetEffect.Burst b:
                    // 跟班睡不睡看指针停了多久，大脑那边的 Zzz 不搬过去
                    if (IsFollowing) { if (b.Emoji != "💤") tagalong?.Puff(b.Emoji, b.Count, b.Size, b.Rise); }
                    else Burst(b.Emoji, b.Count, b.Size, b.Rise);
                    break;
                case PetEffect.Squash q: body.Impulse(q.Amount); break;
                case PetEffect.Hop h: body.Hop(h.Speed); break;
                case PetEffect.Jump j: body.Jump(new Vec(j.To.X, j.To.Y)); break;
                case PetEffect.Undock: body.Undock(); break;
                case PetEffect.HideBubble: if (!Chatting) { bubble.Hide(); tagalong?.Hush(); } break;
                case PetEffect.RevealFile r: stage.RevealFile(r.Path); break;
                case PetEffect.ChooseDockSide:
                    var scr = Screens.AtFeet(stage.Ground, body.Feet);
                    dockScreen = scr;
                    body.PrepareDock(DockSideFor(scr));
                    break;
            }
        }
    }

    // MARK: 鼠标：穿透 + 摸头

    /// 返回鼠标是否停在桌宠身上
    bool UpdateMouse(Vec m, double dt)
    {
        var head = Offset(HeadPx);
        var hit = Offset(HitPx);
        // 鼠标不在桌宠身上时让点击穿透到下面的窗口
        bool over = head.Contains(m) || hit.Contains(m);
        double px = body.Px;
        mouseNear = window.Frame.Inset(-120 * px, -120 * px).Contains(m);
        bool through = !(over || brain.Mode == PetMode.Dragging);
        if (window.ClickThrough != through) window.ClickThrough = through;

        bool onHead = brain.Mode != PetMode.Dragging && !desk.MouseButtonDown && head.Inset(-4 * px, -4 * px).Contains(m);
        // 摸头按「点」算（和 Mac 一样的手势）
        if (rub.Update(new PointD(m.X / px, m.Y / px), onHead, dt))
        {
            brain.Petted();
            stage.Tally(DayTally.Kind.Petted, 1);
            Flush();
        }
        return over;
    }

    /// 躲边时鼠标是否靠近露在屏幕里的那部分
    bool MouseNearDocked(Vec m)
    {
        var vf = CurrentScreen().Visible;
        double px = body.Px;
        return Offset(ShapePx).Intersect(vf.Inset(-1, -1)) is { } visible && visible.Inset(-70 * px, -50 * px).Contains(m);
    }

    // MARK: 拖拽 / 扔 / 戳（窗口收到的鼠标）

    void IPetWindowEvents.MouseDown(Vec at) => BeginDrag(at);
    void IPetWindowEvents.MouseMoved(Vec at) => DragMoved(at);
    void IPetWindowEvents.MouseUp(Vec at) => EndDrag(at);
    void IPetWindowEvents.MouseLost() => CancelDrag();
    void IPetWindowEvents.RightClick(Vec at) => stage.ShowMenu(this, at);
    void IPetWindowEvents.DoubleClick(Vec at) => stage.OpenChat(this);

    internal void BeginDrag(Vec m)
    {
        if (IsConcealed) return;
        brain.BeginDrag();
        body.BeginDrag(m, desk.Now);
    }

    internal void DragMoved(Vec m)
    {
        if (brain.Mode != PetMode.Dragging) return;
        body.DragMoved(m, desk.Now);
        Render();
    }

    // 丢失捕获时没有可靠的松手坐标，不补采样，不触发戳、甩或吸附。
    void CancelDrag()
    {
        if (brain.Mode != PetMode.Dragging) return;
        body.Place(body.Feet, CurrentScreen());
        brain.Released(new ReleaseOutcome.Thrown(0));
        Flush();
    }

    internal void EndDrag(Vec m)
    {
        if (brain.Mode != PetMode.Dragging) return;
        var scr = ScreenAt(m);
        var outcome = body.Release(m, desk.Now, scr, ShapePx, side => SideBlocked(scr, side));
        if (outcome is ReleaseOutcome.DockedAtEdge or ReleaseOutcome.Flung) dockScreen = scr;
        brain.Released(outcome);
        Flush();
    }

    // MARK: 吃文件（拖文件到桌宠身上 → 移到回收站）

    public void FileHover(bool on) { brain.FileHover(on); Flush(); }

    /// 文件拖到身上松手：一个个放进回收站（放不进去的跳过），吃掉了几个就说几个（和 Mac eatFiles 一样）
    public void FilesDropped(IReadOnlyList<string> paths) => EatFiles(paths);

    public int EatFiles(IReadOnlyList<string> paths)
    {
        int n = 0;
        foreach (var p in paths)
        {
            try { RecycleBin.Send(p); n++; }
            catch (Exception) { }
        }
        AteFiles(n);
        return n;
    }

    /// 窗口能不能接住拖来的文件（自测看）
    public bool AcceptsFiles => window is Win32PetWindow w && w.AcceptsFiles;

    public void AteFiles(int n)
    {
        brain.AteFiles(n);
        stage.Tally(DayTally.Kind.Fed, n);
        Flush();
    }

    // MARK: 食物（食物归 Stage 管，大家共享）

    /// 要去吃的那份：舞台分给它的（还在地上的话），否则最近的
    FoodItem? Food()
    {
        if (IsFollowing) return null;
        // 只去够自己这块屏幕上的（Mac 审计加的：别的屏幕上的走不过去）
        var area = CurrentScreen().Visible;
        if (TargetFood is { OnGround: true, Held: false } f && area.Contains(f.Pos, 1) && stage.EdibleFoods.Contains(f)) return f;
        double x = body.Feet.X;
        return stage.EdibleFoods.Where(f => area.Contains(f.Pos, 1)).MinBy(f => Math.Abs(f.Pos.X - x));
    }

    /// 食物被拖到它身上松手 = 亲手喂。返回是否吃了
    internal bool TryHandFeed(FoodItem f)
    {
        if (IsConcealed || IsFollowing || brain.Mode == PetMode.Dragging) return false;
        double px = body.Px;
        var r = Offset(ShapePx).Inset(-12 * px, -12 * px);
        if (!r.Contains(new Vec(f.Pos.X, f.Pos.Y + 24 * px))) return false;
        brain.Interacted();
        Eat(f, handFed: true);
        return true;
    }

    void Eat(FoodItem f, bool handFed = false)
    {
        var rival = stage.Rival(f, this);
        stage.FoodEaten(f, this, handFed);
        brain.Ate(handFed, rival?.Name);
        Flush();
    }

    // MARK: 和同伴

    /// 舞台上给几只之间的规则用的样子
    internal SocialPet Social(int id)
    {
        var screen = CurrentScreen();
        var area = screen.Visible;
        double px = body.Px;
        var (lo, hi) = body.Perch is { } p ? (p.MinX + 24 * px, Math.Max(p.MinX + 24 * px, p.MaxX - 24 * px))
                                           : (area.MinX + 60 * px, area.MaxX - 60 * px);
        var m = brain.Mode;
        return new SocialPet(id, body.Feet.X, body.Feet.Y, ShapePx.Width, body.StandingOn,
                             !IsConcealed && !brain.IsHidden && m != PetMode.Falling && m != PetMode.Dragging && body.OnSurface(screen),
                             m, brain.Goal, lo, hi);
    }

    /// 碰到同伴：转过去对着它，delay 秒后挥手。返回是否理它了
    internal bool Meet(PetActor other, double delay, bool reply)
    {
        if (!brain.Meet(other.Name, delay, reply)) return false;
        body.Face(other.Feet.X);
        Flush();
        return true;
    }

    /// 它要去吃的那份被同伴吃了
    internal void LostFood(PetActor eater, bool handFed)
    {
        brain.LostFood(eater.Name, handFed, body.Feet.X, eater.Feet.X);
        Flush();
    }

    // MARK: 屏幕

    /// 选离得近的那一边；如果那一边连着另一块屏幕，就换另一边（免得露到隔壁屏幕上）
    double DockSideFor(ScreenInfo scr)
    {
        bool leftBlocked = SideBlocked(scr, -1), rightBlocked = SideBlocked(scr, 1);
        bool preferRight = body.Feet.X > scr.Frame.MidX;
        if (preferRight && !rightBlocked) return 1;
        if (!preferRight && !leftBlocked) return -1;
        if (!rightBlocked) return 1;
        if (!leftBlocked) return -1;
        return preferRight ? 1 : -1;
    }

    /// 这一侧是否紧挨着另一块屏幕
    bool SideBlocked(ScreenInfo scr, double side)
    {
        var f = scr.Frame;
        var probe = side > 0 ? new Box(f.MaxX, f.MinY, f.MaxX + 20, f.MaxY) : new Box(f.MinX - 20, f.MinY, f.MinX, f.MaxY);
        return stage.Ground.Any(s => s.Handle != scr.Handle && s.Frame.Intersect(probe) != null);
    }

    ScreenInfo ScreenAt(Vec p) => Screens.At(stage.Ground, p);

    ScreenInfo CurrentScreen()
    {
        // 躲边、走去躲边、从边上滑出来、被甩向边上时，脚底可能在屏幕外，按那块屏幕算
        if ((brain.IsHidden || body.ExitingDock || body.SnapSide != 0) && dockScreen is { } d)
            return stage.Ground.FirstOrDefault(s => s.Handle == d.Handle) ?? d;
        return Screens.AtFeet(stage.Ground, body.Feet);
    }

    // MARK: 外形（像素，相对脚底，y 朝上）

    Box Scaled(Box b) { double u = body.Unit; return new Box(b.MinX * u, b.MinY * u, b.MaxX * u, b.MaxY * u); }
    Box HeadPx => Scaled(look.HeadRect);
    Box HitPx => Scaled(look.HitRect);
    /// 身体外形（头 ∪ 身子）
    Box ShapePx
    {
        get
        {
            Box h = HeadPx, b = HitPx;
            return new Box(Math.Min(h.MinX, b.MinX), Math.Min(h.MinY, b.MinY), Math.Max(h.MaxX, b.MaxX), Math.Max(h.MaxY, b.MaxY));
        }
    }
    Box Offset(Box b) => new(b.MinX + body.Feet.X, b.MinY + body.Feet.Y, b.MaxX + body.Feet.X, b.MaxY + body.Feet.Y);

    /// 窗口大小（点）：只放大不缩小，小一点时气泡照样有地方放
    (double W, double H) WinPoints => (WinW * Math.Max(1, Scale), WinH * Math.Max(1, Scale));

    // MARK: 冒 emoji

    sealed record Particle(SKImage Image, double X, double Y, double Size, double Rise, double Dx, double Duration, double Delay)
    {
        public double Age;
    }

    void Burst(string e, int count, double size, double rise)
    {
        var (w, _) = WinPoints;
        double k = Scale;
        double baseY = FeetY + (look.HeadRect.MaxY - 10) * k;
        var img = Emoji.Image(e, 96);
        for (int i = 0; i < count; i++)
        {
            double x = w / 2 + (fxRng.NextDouble() * 60 - 30) * k, y = baseY + (fxRng.NextDouble() * 20 - 10) * k;
            particles.Add(new Particle(img, x, y, size * k, (rise + fxRng.NextDouble() * 30) * k, (fxRng.NextDouble() * 50 - 25) * k, 1.1, i * 0.15));
        }
    }

    void TickParticles(double dt)
    {
        foreach (var p in particles) p.Age += dt;
        particles.RemoveAll(p => p.Age > p.Delay + p.Duration);
    }

    // MARK: 画

    RigState Rig => new()
    {
        T = brain.T, Mode = brain.Mode, ModeTime = brain.ModeTime, WalkPhase = body.WalkPhase, Facing = body.Facing,
        Squash = body.Squash, Swing = body.Swing, Perched = body.Perch != null, Reveal = body.Reveal,
        Holding = brain.Prop is { } p && p.Kind.Shown(brain.Mode) ? p.Kind : null,
        Variant = brain.Variant,
        Talking = brain.T < talkUntil, BlinkSeed = blinkSeed, Look = gaze.Value,
        Hungry = brain.Hunger < 25, AwaitingFood = brain.Mode == PetMode.Walking && brain.Goal is WalkGoal.Food,
    };

    /// 画和贴到屏幕上各花了多少时间（耗电自测看哪里费）
    public static double DrawSeconds, PresentSeconds;
    static readonly System.Diagnostics.Stopwatch timer = System.Diagnostics.Stopwatch.StartNew();

    void Render()
    {
        if (IsConcealed) return;
        double t0 = timer.Elapsed.TotalSeconds;
        double px = body.Px, u = body.Unit;
        var (wp, hp) = WinPoints;
        int w = (int)Math.Ceiling(wp * px), h = (int)Math.Ceiling(hp * px);
        // 脚底在屏幕上的位置（可以是小数）。窗口只能放在整数像素上，零头画进画布里，走得慢也不会一格一格地跳
        double fx = body.Feet.X, fy = -body.Feet.Y;                  // Windows 屏幕坐标（y 朝下）
        double left = fx - wp * px / 2, top = fy - (hp - FeetY) * px;
        int wx = (int)Math.Floor(left), wy = (int)Math.Floor(top);
        float dx = (float)(left - wx), dy = (float)(top - wy);
        var c = window.BeginFrame(w, h);
        var feet = new SKPoint((float)(wp * px / 2 + dx), (float)((hp - FeetY) * px + dy));

        // 脚下的影子：踩着地面 / 窗口顶边时才有，压扁时变宽
        if (body.OnSurface(CurrentScreen()) && brain.Mode is not (PetMode.Docked or PetMode.Dragging or PetMode.Falling))
        {
            float sw = (float)(84 * Scale * px * (2 - body.Squash)), sh = (float)(16 * Scale * px);
            using var shader = SKShader.CreateRadialGradient(new SKPoint(0, 0), 1, [new SKColor(0, 0, 0, 56), SKColors.Transparent], SKShaderTileMode.Clamp);
            using var paint = new SKPaint { IsAntialias = true, Shader = shader };
            c.Save();
            c.Translate(feet.X, feet.Y);
            c.Scale(sw / 2, sh / 2);
            c.DrawCircle(0, 0, 1, paint);
            c.Restore();
        }
        var rig = Rig;
        look.Draw(c, feet, u, rig);
        // 道具：拿在手上的跟着身子，键盘放在脚前面的地上（Mac PropLayers）
        props.Draw(c, look, c.TotalMatrix.PreConcat(SKMatrix.CreateTranslation(feet.X, feet.Y)).PreConcat(SKMatrix.CreateScale((float)u, (float)-u)),
                   brain.Prop, brain.Mode, brain.T, u);

        // 特效和气泡：窗口里的「点」，原点在窗口左下角、y 朝上（和 Mac 一样）
        c.Save();
        c.Translate(dx, (float)(hp * px) + dy);
        c.Scale((float)px, (float)-px);
        foreach (var p in particles)
        {
            double t = p.Age - p.Delay;
            if (t < 0) continue;
            double k = Math.Min(1, t / p.Duration);
            double ease = 1 - (1 - k) * (1 - k);                      // 先快后慢
            double alpha = k < 0.15 ? k / 0.15 : k < 0.6 ? 1 : 1 - (k - 0.6) / 0.4;
            float x = (float)(p.X + p.Dx * ease), y = (float)(p.Y + p.Rise * ease), s = (float)p.Size;
            using var paint = new SKPaint { Color = SKColors.White.WithAlpha((byte)(alpha * 255)) };
            c.Save();
            c.Translate(x, y);
            c.Scale(1, -1);
            c.DrawImage(p.Image, SKRect.Create(-s / 2, -s / 2, s, s), new SKSamplingOptions(SKFilterMode.Linear), paint);
            c.Restore();
        }
        bubble.Draw(c);
        c.Restore();

        double t1 = timer.Elapsed.TotalSeconds;
        window.Present(wx, wy);
        DrawSeconds += t1 - t0;
        PresentSeconds += timer.Elapsed.TotalSeconds - t1;
    }

    /// 更安静：除了安静，也没有 emoji 在飘、气泡没在淡入淡出。这时只剩呼吸、晃脑袋这种很慢的动作，
    /// 舞台降到 15 帧（一帧最多挪零点几个像素，看不出一跳一跳）
    internal bool IsStill => IsConcealed || IsFollowing || (IsCalm && particles.Count == 0 && !bubble.Animating);

    /// 安静：站着 / 睡着 / 躲在边上，身子不在动，鼠标也不在旁边，气泡和 emoji 都没在动。全部安静时舞台降到 30 帧，省电
    internal bool IsCalm
    {
        get
        {
            if (IsConcealed || IsFollowing) return true;      // 桌面上看不见它，跟班自己另算
            switch (brain.Mode)
            {
                case PetMode.Idle or PetMode.Sleeping or PetMode.Docked or PetMode.Lying: break;
                case PetMode.Sitting when body.Perch == null: break;     // 坐在窗口边上腿在晃，不算安静
                default: return false;
            }
            // 和 Mac 一样：冒出来的 emoji（睡觉的 💤）不算在动，30 帧也够顺
            return !mouseNear && Math.Abs(body.Squash - 1) < 0.003
                   && Math.Abs(body.Vel.X) < 0.5 && Math.Abs(body.Vel.Y) < 0.5;
        }
    }

    public void Dispose()
    {
        window.Dispose();
        look.Dispose();
        props.Dispose();
        bubble.Dispose();
    }
}
