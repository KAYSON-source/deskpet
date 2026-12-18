namespace Tufty.Core;

// 桌宠的大脑：照着 Mac 版 Sources/PetCore/PetBrain.swift 一行一行翻的。
// 规则、数字、台词、随机数用的顺序都一样：同一个种子，两边做的事一样

// MARK: - 大脑和外界交流用的类型

public enum PetMode
{
    Idle, Walking, Sleeping, Dragging, Falling, Eating, Happy, Excited,
    /// 躲在屏幕侧边，只露出一点
    Docked,
    /// 坐下（站在窗口顶上时腿垂下来晃）
    Sitting,
    /// 趴着
    Lying,
    /// 打滚（边滚边往前走）
    Rolling,
    /// 伸懒腰（睡醒、发呆久了）
    Stretching,
}

/// 走路的目的地（只在 Mode == Walking 时有意义）
public abstract record WalkGoal
{
    /// 随便走走，走到这个 x
    public sealed record Wander(double X) : WalkGoal;
    /// 去吃最近的食物
    public sealed record Food : WalkGoal;
    /// 走到侧边躲起来
    public sealed record Dock : WalkGoal;
    /// 走到睡着的同伴旁边这个 x，挨着它睡
    public sealed record Snuggle(double X) : WalkGoal;
}

/// 大脑想让身体 / 界面做的事
public abstract record PetEffect
{
    public sealed record Say(string Text, double Duration) : PetEffect;
    /// 台词本里的话（模型按人设写好的）：照原样说，不再混口头禅、称呼
    public sealed record SayAsIs(string Text, double Duration) : PetEffect;
    /// 冒出一串 emoji 粒子
    public sealed record Burst(string Emoji, int Count, double Size, double Rise) : PetEffect;
    /// 给挤压弹簧一个冲量（负数 = 压扁）
    public sealed record Squash(double Amount) : PetEffect;
    /// 原地往上蹦，参数是竖直初速度
    public sealed record Hop(double Speed) : PetEffect;
    /// 跳到某个地方（窗口顶上），身体自己算抛物线
    public sealed record Jump(PointD To) : PetEffect;
    /// 从边上滑出来
    public sealed record Undock : PetEffect;
    /// 选躲哪一边（要看有几块屏幕，交给外面决定）
    public sealed record ChooseDockSide : PetEffect;
    public sealed record HideBubble : PetEffect;
    /// 在文件夹里显示这个文件（点了叼来的下载文件）
    public sealed record RevealFile(string Path) : PetEffect;
}

/// 身体（物理）告诉大脑发生了什么
public abstract record BodyEvent
{
    /// 落地；Settled = 不再弹了
    public sealed record Landed(double Impact, bool Settled) : BodyEvent;
    /// 随便走走走到了
    public sealed record Arrived : BodyEvent;
    /// 走到食物跟前了
    public sealed record ReachedFood : BodyEvent;
    /// 已经贴在屏幕边上
    public sealed record Docked : BodyEvent;
    /// 脚下悬空
    public sealed record LostGround : BodyEvent;
}

/// 松开鼠标那一下是什么手势（由身体根据速度和位置判断）
public abstract record ReleaseOutcome
{
    /// 点了一下
    public sealed record Poke : ReleaseOutcome;
    /// 在屏幕边上松手，直接贴住
    public sealed record DockedAtEdge : ReleaseOutcome;
    /// 朝边上用力一甩，正飞过去
    public sealed record Flung : ReleaseOutcome;
    /// 普通地扔出去
    public sealed record Thrown(double Speed) : ReleaseOutcome;
}

/// 电脑上发生的事（感官发出、大脑订阅）
public abstract record PetEvent
{
    /// 用户离开电脑（一段时间没碰键盘鼠标）
    public sealed record UserAway : PetEvent;
    public sealed record UserBack : PetEvent;
    /// 深夜还在用电脑
    public sealed record LateNight : PetEvent;
    /// 电脑联动的一件事（一般由舞台按 Dispatcher 派过来）
    public sealed record Computer(Happening Happening) : PetEvent;
}

/// 每一帧大脑需要知道的桌宠周围的情况。全部由外面传进来，大脑自己不读系统状态，所以可以用假数据测试
public sealed record BrainInput(double Dt)
{
    /// 桌宠现在的横坐标
    public double FeetX { get; init; } = 700;
    /// 当前屏幕的可用区域
    public RectD Area { get; init; } = new(0, 0, 1440, 875);
    /// 地上有没有能吃的
    public bool FoodAvailable { get; init; }
    /// 鼠标停在它身上
    public bool MouseOverPet { get; init; }
    /// 躲边时鼠标靠近露出来的那部分
    public bool MouseNearPet { get; init; }
    /// 站在窗口顶上时，这条顶边能走的范围（站在地上是 null）
    public (double Lo, double Hi)? Span { get; init; }
    /// 附近有个跳得上去的窗口顶边：落脚点
    public PointD? JumpTarget { get; init; }
    /// 附近有同伴在睡觉：挨着它睡的位置
    public double? SleepSpot { get; init; }
    /// 有同伴和它抢同一份食物
    public bool Racing { get; init; }
    /// 你离开了：先等同伴睡下，再去挨着它睡
    public bool WaitForBuddy { get; init; }
}

/// 事件总线：发布 / 订阅。只在界面线程用
public sealed class EventBus
{
    readonly List<(int Id, Action<PetEvent> Fn)> handlers = [];
    int nextId;
    readonly List<(PetEvent Event, DateTimeOffset At)> history = [];

    /// 最近发生过的事件（调试用），最多保留 100 条
    public IReadOnlyList<(PetEvent Event, DateTimeOffset At)> History => history;

    public int Subscribe(Action<PetEvent> fn)
    {
        nextId++;
        handlers.Add((nextId, fn));
        return nextId;
    }

    public void Unsubscribe(int token) => handlers.RemoveAll(h => h.Id == token);

    /// 按订阅顺序通知所有订阅者
    public void Publish(PetEvent e, DateTimeOffset? at = null)
    {
        history.Add((e, at ?? DateTimeOffset.UtcNow));
        if (history.Count > 100) history.RemoveRange(0, history.Count - 100);
        foreach (var h in handlers.ToList()) h.Fn(e);
    }
}

// MARK: - 大脑

/// 桌宠的大脑：状态机 + 饱食度 + 台词。
/// 只决定「想干什么」，不管「怎么动」，也不碰窗口、鼠标、系统时间。
/// 用法：每帧 Tick(input)；有事发生就调对应的方法；然后 Drain() 取出要执行的效果
public sealed class PetBrain
{
    /// 多久不理它就去躲起来（秒）
    public const double AutoHideDelay = 25.0;
    /// 伸一次懒腰多久（秒）
    public const double StretchLength = 1.9;
    /// 打滚往前滚的速度
    public const double RollSpeed = 140;

    public static string[] IdleLinesDefault => Text.Lines("personality.easygoing.idle");
    public static string[] PetLinesDefault => Text.Lines("personality.easygoing.pet");
    public static string[] PokeLinesDefault => Text.Lines("personality.easygoing.poke");
    public static string[] EatLinesDefault => Text.Lines("personality.easygoing.eat");
    public static string[] HungryLines => Text.Lines("pet.hungry");
    public static string[] OuchLines => Text.Lines("pet.ouch");
    public static string[] NagLines => Text.Lines("pet.lateNight");

    public PetMode Mode { get; private set; } = PetMode.Idle;
    public double ModeTime { get; private set; }
    public double ModeDuration { get; private set; } = 2.0;
    public WalkGoal Goal { get; private set; } = new WalkGoal.Wander(0);
    /// 同一个动作的第几种样子（比如趴着：侧躺 / 下巴搁手上），每次换动作时随机挑
    public int Variant { get; private set; }
    public double T { get; private set; }
    /// 饱食度、亲密度、计数（存盘由外面负责）
    public PetStats Stats { get; set; } = new();
    /// 饱食度 0…100，大约一小时饿完
    public double Hunger { get => Stats.Hunger; set => Stats.Hunger = value; }
    public bool ManualSleep { get; private set; }
    /// 在空中时被哄睡了：落稳就睡
    public bool SleepAfterLanding { get; private set; }
    public bool AutoHide { get; set; } = true;
    /// 性格（影响走动、发呆、话多不多、躲边、亲密度、台词）
    public PetPersonality Personality { get; set; } = PetPersonality.Easygoing;
    /// 饿了多久念叨一次（秒，按设置里的提醒频率）
    public double HungerNagInterval { get; set; } = ReminderFrequency.Normal.HungerInterval();
    /// 慵懒的自己打盹：到这个时间自己醒
    public double? NapUntil { get; private set; }
    /// 躲边时要不要多探出来一点
    public bool WantsReveal { get; private set; }
    /// 用户离开了电脑
    public bool UserAway { get; private set; }
    /// 正在和同伴抢食物（跑得更快）
    public bool Racing { get; private set; }
    /// 挨着同伴睡的（自测、界面用）
    public bool Snuggling { get; private set; }
    /// 等着跟同伴打招呼：到这个时间挥手（先停下来转过去）
    double? greetAt;
    string greetName = "";
    bool greetReply;
    /// 过一会儿再说的一句（抢输了先退开再嘟囔）
    (double At, string Text)? pendingSay;
    /// 你什么时候离开的（等同伴先睡最多等一会儿）
    double awaySince;
    public const double WaitForBuddyLimit = 8.0;

    // 电脑联动
    /// 免打扰（全屏、开会、专注）：自己不主动说话；你直接逗它（摸、戳、喂）照样回你
    public bool Quiet { get; set; }
    /// 电脑很热：拿扇子、冒汗
    public bool Hot { get; private set; }
    /// 电脑快没电了：走得慢
    public bool LowPower { get; private set; }
    /// 在陪你做一件事（专注时看书、打字时敲键盘）：坐着不乱跑
    public Activity? CurrentActivity { get; private set; }
    /// 被会议提醒 / 开会打断的那件事：放下牌子、开完会接着做
    Activity? pausedActivity;
    /// 专注时坐的位置（接着看书时走回去）
    double? focusX;
    /// 接着看书：先走回屏幕下角再坐下
    double? returnTo;
    /// 一会儿就放下的道具（叼来的文件、会议牌子）
    (Prop Prop, double Until)? held;
    double nextSweat;
    /// 最近一帧的屏幕区域（走到屏幕中间举牌用）
    RectD lastArea = new(0, 0, 1440, 875);
    double lastFeetX = 700;
    /// 正在回应你的操作（免打扰时也说话）
    bool replying;

    /// 现在手里 / 身边的道具：叼来的文件、牌子优先，其次是在做的事，再其次是热了拿扇子
    public Prop? Prop
    {
        get
        {
            if (held is { } h) return h.Prop;
            return CurrentActivity switch
            {
                Activity.Reading => new Prop.Book(),
                Activity.Typing => new Prop.Keyboard(),
                _ => Hot ? new Prop.Fan() : null,
            };
        }
    }

    double lastInteract;
    bool wasSleeping, wasDocked;
    bool mouseWasNear;
    double nextPeek = 50.0, peekUntil;
    double nextZ, nextHungry = 60.0;
    /// 有一句「快去睡觉」等着说（等它闲下来）
    bool pendingNag;
    readonly PetRandom rng;
    /// 只影响长什么样，不影响行为
    readonly PetRandom variantRng = new();
    readonly List<PetEffect> outbox = [];

    public PetBrain(PetRandom? rng = null) { this.rng = rng ?? new PetRandom(); }

    public bool IsHidden => Mode == PetMode.Docked || (Mode == PetMode.Walking && Goal is WalkGoal.Dock);

    public double WalkSpeed
    {
        get
        {
            if (Mode == PetMode.Rolling) return RollSpeed;
            bool food = Mode == PetMode.Walking && Goal is WalkGoal.Food;
            if (fetch != null) return 110 * Personality.WalkScale() * (LowPower ? 0.6 : 1);   // 取快递：小跑
            return (food ? (Racing ? 125 : 95) : (Hunger < 20 ? 35 : 58)) * Personality.WalkScale() * (LowPower ? 0.6 : 1);
        }
    }

    /// 多久不理它就去躲边（按性格）
    public double AutoHideAfter => AutoHideDelay * Personality.AutoHideScale();

    /// 取出（并清空）累积的效果
    public List<PetEffect> Drain()
    {
        var o = outbox.ToList();
        outbox.Clear();
        return o;
    }

    // MARK: 每帧

    public void Start() => SetMode(PetMode.Falling);

    public void Tick(BrainInput i)
    {
        T += i.Dt; ModeTime += i.Dt;
        Hunger = Math.Max(0, Hunger - i.Dt / 36);
        lastArea = i.Area;
        lastFeetX = i.FeetX;
        if (held is { } h && T >= h.Until)
        {
            bool wasSign = HoldingSign;
            held = null;
            if (wasSign) ResumeActivity();
        }
        // 取快递半路被打断（被拖走、去吃东西、掉下去）：落稳了就直接把文件放在身边
        if (fetch != null && Mode != PetMode.Walking && Mode != PetMode.Falling && Mode != PetMode.Dragging) FetchStep(arrived: false);
        if (fetch != null && Mode == PetMode.Walking && (Goal is WalkGoal.Food or WalkGoal.Dock)) FetchStep(arrived: false);
        if (Hot && Awake && T > nextSweat)
        {
            nextSweat = T + Rand(2.5, 4);
            Emit(new PetEffect.Burst("💦", 1, 18, 40));
        }
        if (i.MouseOverPet && Mode != PetMode.Docked) lastInteract = T;   // 鼠标停在它身上也算在陪它玩

        // 抢食物：刚发现有同伴和它抢同一份，喊一声
        bool wasRacing = Racing;
        Racing = i.Racing && Mode == PetMode.Walking && Goal is WalkGoal.Food;
        if (Racing && !wasRacing && Rand() < 0.5) Say(Pick(Personality.RaceLines()), 1.4);

        if (!Listening && pendingSay is { } p && (T >= p.At || Mode != PetMode.Walking))
        {
            pendingSay = null;
            if (Mode != PetMode.Sleeping && Mode != PetMode.Dragging) Say(p.Text);
        }

        // 和同伴打招呼（停下来转过去之后）
        if (greetAt is { } g && T >= g)
        {
            greetAt = null;
            if (Mode == PetMode.Idle) Wave();
        }

        switch (Mode)
        {
            case PetMode.Walking:
                if (Listening) SetMode(PetMode.Idle, 3);                          // 在听你说话：停下
                else if (Goal is WalkGoal.Food) { if (!i.FoodAvailable) SetMode(PetMode.Idle, 1); }   // 食物被拿走了
                else if (i.FoodAvailable) GoToFood();
                else if (Goal is WalkGoal.Snuggle)
                {
                    // 同伴醒了（或者旁边被占了）就不去了；还睡着就跟着它的位置走
                    if (i.SleepSpot is { } s) Goal = new WalkGoal.Snuggle(s); else SetMode(PetMode.Idle, 1);
                }
                break;

            case PetMode.Idle or PetMode.Sitting or PetMode.Lying:
                if (Listening)
                {
                    // 在听你说话：原地待着（站着的隔一会儿换个站姿，坐着躺着的就这样）
                    lastInteract = T;
                    if (Mode == PetMode.Idle && ModeTime > ModeDuration) SetMode(PetMode.Idle, 3);
                }
                else if (i.FoodAvailable) GoToFood();
                else if (greetAt != null) { }
                else if (HoldingSign)
                {
                    // 举着会议牌子：站在原地等你看到，不乱跑、不去躲边
                    if (Mode != PetMode.Idle || ModeTime > ModeDuration) SetMode(PetMode.Idle, 4);
                }
                else if (CurrentActivity != null && !UserAway)
                {
                    // 陪你专注 / 打字：一直坐着（接着看书的先走回屏幕下角）
                    if (CurrentActivity == Activity.Reading && returnTo is { } x)
                    {
                        returnTo = null;
                        if (Math.Abs(x - i.FeetX) > 30) { Goal = new WalkGoal.Wander(x); SetMode(PetMode.Walking); }
                    }
                    else if (Mode != PetMode.Sitting) SetMode(PetMode.Sitting, double.PositiveInfinity);
                }
                else if (AutoHide && T - lastInteract > AutoHideAfter) GoDock();
                else if (UserAway)
                {
                    if (i.SleepSpot is { } s) GoSnuggle(s);
                    else if (!(i.WaitForBuddy && T - awaySince < WaitForBuddyLimit)) Sleep(manual: false);
                }
                else if (ModeTime > ModeDuration) { if (Mode == PetMode.Idle) DecideNext(i); else GetUp(); }
                break;

            case PetMode.Stretching:
                if (i.FoodAvailable) GoToFood();
                else if (ModeTime > ModeDuration) SetMode(PetMode.Idle, Rand(1, 2.5));
                break;

            case PetMode.Rolling:
                if (Listening) SetMode(PetMode.Idle, 3);
                else if (i.FoodAvailable) GoToFood();
                break;

            case PetMode.Docked:
                if (i.MouseNearPet && !mouseWasNear && Rand() < 0.35)
                    Say(Pick(Text.Lines("pet.dockedMouseNear")), 1.8);
                mouseWasNear = i.MouseNearPet;
                if (T > nextPeek) { peekUntil = T + 1.6; nextPeek = T + Rand(35, 70); }   // 偶尔自己偷看一眼
                WantsReveal = i.MouseNearPet || T < peekUntil;
                if (i.FoodAvailable) { Undock(); GoToFood(); }
                break;

            case PetMode.Sleeping:
                if (T > nextZ) { nextZ = T + 1.4; Emit(new PetEffect.Burst("💤", 1, 18, 50)); }
                if (NapUntil is { } n && T > n) { NapUntil = null; Wake(Text.One("pet.napOver")); }
                break;

            case PetMode.Eating or PetMode.Happy:
                if (ModeTime > ModeDuration) SetMode(PetMode.Idle, Rand(1, 3));
                break;
        }

        // 深夜催睡觉 / 饿了要吃的
        if ((Mode is PetMode.Idle or PetMode.Sitting or PetMode.Lying) && !HoldingSign && !Listening)
        {
            if (pendingNag)
            {
                pendingNag = false;
                Say(Pick(NagLines));
            }
            else if (Hunger < 25 && T > nextHungry)
            {
                nextHungry = T + HungerNagInterval;
                Say(Pick(HungryLines));
            }
        }
    }

    // MARK: 电脑上发生的事

    public void React(PetEvent e)
    {
        switch (e)
        {
            case PetEvent.UserAway:
                if (!UserAway) awaySince = T;
                UserAway = true;          // 下次闲着的时候就去睡觉
                break;
            case PetEvent.UserBack:
                UserAway = false;
                if (Mode == PetMode.Sleeping && !ManualSleep) Wake(Text.One("pet.userBack"));
                break;
            case PetEvent.LateNight:
                pendingNag = true;        // 等它闲下来再说，不打断正在做的事
                break;
            case PetEvent.Computer c:
                Perform(c.Happening, new Cue());
                break;
        }
    }

    // MARK: 电脑联动

    /// 陪你做的事
    public enum Activity { Reading, Typing }

    /// 醒着、脚踩在地上，能做反应
    bool Awake => Mode is not (PetMode.Sleeping or PetMode.Dragging or PetMode.Falling);

    /// 电脑上发生的一件事派给了它（cue：第几个去的、要不要出声）
    public void Perform(Happening h, Cue cue)
    {
        void Line(LineKey k, string[] a, double d = 2.8, Dictionary<LinePlaceholder, string>? values = null)
        {
            if (!cue.Quiet) Emit(Choose(k, a, cue, values ?? []), d);
        }
        switch (h)
        {
            case Happening.Busy:
                if (!Hot) nextSweat = T + 0.4 + cue.Index * 0.7;
                Hot = true;
                if (Awake) Line(LineKey.Busy, Text.Lines("link.busy.say"));
                break;
            case Happening.Overheated:
                Hot = true;
                if (Awake && !IsHidden)
                {
                    SetMode(PetMode.Lying, 8);
                    Emit(new PetEffect.Burst("🥵", 1, 22, 45));
                    Line(LineKey.Overheated, Text.Lines("link.overheated.say"));
                }
                break;
            case Happening.Cooled:
                if (!Hot) return;
                Hot = false;
                if (Awake) Line(LineKey.Cooled, Text.Lines("link.cooled.say"));
                break;
            case Happening.BatteryLow b:
                LowPower = true;
                if (Awake && !IsHidden)
                {
                    if (Mode is PetMode.Idle or PetMode.Sitting) SetMode(PetMode.Stretching, StretchLength);
                    int p = b.Percent;
                    Line(LineKey.BatteryLow, Text.Lines("link.batteryLow.say", ("百分比", $"{p}")), 2.8,
                         new() { [LinePlaceholder.Battery] = $"{p}%" });
                }
                break;
            case Happening.PluggedIn:
                if (!LowPower) return;
                LowPower = false;
                if (Awake && !IsHidden)
                {
                    Emit(new PetEffect.Hop(380)); SetMode(PetMode.Falling);
                    Emit(new PetEffect.Burst("⚡️", 2, 20, 50));
                    Line(LineKey.PluggedIn, Text.Lines("link.pluggedIn.say"));
                }
                break;
            case Happening.GameOpened g:
                if (!Awake) return;
                if (Mode == PetMode.Docked) Undock();
                SetMode(PetMode.Happy, 1.8);
                Emit(new PetEffect.Burst("🎮", 1, 22, 50));
                Line(LineKey.GameOpened, Text.Lines("link.gameOpened.say", ("App", g.App)), 2.8, new() { [LinePlaceholder.App] = g.App });
                break;
            case Happening.MeetingStarted:
                // 开会：自己躲到边上不出声（在看书、打字的先放下，开完会接着）
                SetAsideActivity();
                if (Mode != PetMode.Docked && Mode != PetMode.Dragging) GoDock();
                break;
            case Happening.MeetingEnded:
                if (Mode == PetMode.Docked) { Undock(); SetMode(PetMode.Idle, 1.5); }
                ResumeActivity();
                if (Awake) Line(LineKey.MeetingEnded, Text.Lines("link.meetingEnded.say"));
                break;
            case Happening.Copied c:
                if (!Awake) return;
                Emit(new PetEffect.Burst("📝", 1, 20, 55));
                if (c.Burst) Line(LineKey.CopiedBurst, Text.Lines("link.copiedBurst.say"));
                break;
            case Happening.Screenshot:
                if (!Awake || IsHidden) return;
                SetMode(PetMode.Happy, 1.8);
                Emit(new PetEffect.Burst("✌️", 1, 24, 45));
                Line(LineKey.Screenshot, Text.Lines("link.screenshot.say"));
                break;
            case Happening.FocusStarted:
                CurrentActivity = Activity.Reading;
                pausedActivity = null;
                focusX = FocusSpot(cue.Index);
                returnTo = null;
                if (Mode == PetMode.Docked) Undock();
                if (Mode == PetMode.Sleeping && !ManualSleep) Wake(Text.One("link.focusStarted.wake"));
                if (Awake)
                {
                    Line(LineKey.FocusStarted, Text.Lines("link.focusStarted.say"));
                    // 走到近的那个屏幕下角坐下看书（几只的话排开），不挡着你干活
                    if (Mode != PetMode.Dragging && Mode != PetMode.Falling)
                    {
                        Goal = new WalkGoal.Wander(focusX ?? FocusSpot(cue.Index));
                        SetMode(PetMode.Walking);
                    }
                }
                break;
            case Happening.BreakStarted:
                CurrentActivity = null;
                if (pausedActivity == Activity.Reading) pausedActivity = null;
                returnTo = null;
                if (Mode == PetMode.Sleeping) Wake(Text.One("link.breakStarted.wake"));
                else if (Awake)
                {
                    StretchNow();
                    Emit(new PetEffect.Burst("🍅", 1, 22, 50));
                }
                if (Awake) Line(LineKey.BreakStarted, Text.Lines("link.breakStarted.say"));
                break;
            case Happening.FocusEnded:
                if (pausedActivity == Activity.Reading) pausedActivity = null;
                returnTo = null;
                if (CurrentActivity == Activity.Reading) { CurrentActivity = null; if (Mode == PetMode.Sitting) SetMode(PetMode.Idle, 1); }
                break;
            case Happening.Downloaded dl:
            {
                var file = new Prop.File(dl.Name, dl.Path);
                Spoken? arrive = cue.Quiet ? null
                    : Choose(LineKey.Downloaded, Text.Lines("link.downloaded.say", ("文件名", dl.Name)), cue, new() { [LinePlaceholder.File] = dl.Name });
                bool free = Mode switch
                {
                    PetMode.Idle or PetMode.Sitting or PetMode.Lying or PetMode.Happy => true,
                    PetMode.Walking => Goal is WalkGoal.Wander,
                    _ => false,
                };
                if (free && CurrentActivity == null && !HoldingSign)
                {
                    // 跑到近的屏幕边上去「取快递」，叼着文件回到原来的地方
                    double edge = lastFeetX < lastArea.MidX ? lastArea.MinX + 45 : lastArea.MaxX - 45;
                    fetch = new Fetch(file, lastFeetX, arrive, false);
                    held = null;
                    Goal = new WalkGoal.Wander(edge);
                    SetMode(PetMode.Walking);
                    Emit(new PetEffect.Burst("📦", 1, 20, 45));
                    if (!cue.Quiet) Say(Text.One("link.downloaded.go"), 1.4);
                }
                else
                {
                    if (Mode == PetMode.Docked) Undock();
                    if (Mode == PetMode.Sleeping) Wake(Text.One("link.downloaded.wake"));
                    held = (file, T + FileHoldTime);
                    if (Awake) SetMode(PetMode.Happy, 1.6);
                    if (arrive is { } a) Emit(a, 3.2);
                }
                break;
            }
            case Happening.MeetingSoon ms:
                if (Mode == PetMode.Docked) Undock();
                if (Mode == PetMode.Sleeping) Wake(Text.One("link.meetingSoon.wake"));
                SetAsideActivity();                 // 在看书、打字的先放下，放下牌子接着做
                held = (new Prop.Sign($"{ms.Time}\n{ms.Title}"), T + SignHoldTime);
                if (Awake)
                {
                    // 走到屏幕中间举牌（几只的话错开一点）
                    Goal = new WalkGoal.Wander(lastArea.MidX + cue.Index * 120);
                    SetMode(PetMode.Walking);
                }
                Line(LineKey.MeetingSoon, Text.Lines("link.meetingSoon.say", ("时间", ms.Time)), 4,
                     new() { [LinePlaceholder.Time] = ms.Time, [LinePlaceholder.Meeting] = ms.Title });
                break;
            case Happening.TypingStarted:
                // 在做别的事（看书、举牌）不理；免打扰时躲在边上的（开会、全屏）不出来
                if (CurrentActivity != null || pausedActivity != null || HoldingSign || (Quiet && IsHidden)) return;
                CurrentActivity = Activity.Typing;
                if (Mode == PetMode.Docked) Undock();
                break;
            case Happening.TypingStopped:
                if (pausedActivity == Activity.Typing) pausedActivity = null;
                if (CurrentActivity == Activity.Typing) { CurrentActivity = null; if (Mode == PetMode.Sitting) SetMode(PetMode.Idle, 1); }
                break;
            case Happening.TypedLong:
                if (Awake) Line(LineKey.TypedLong, Text.Lines("link.typedLong.say"));
                break;
        }
    }

    // MARK: 台词本

    /// 模型按人设写的台词本（开了「会说话」才有）；null = 用内置台词
    public LineBook? LineBook { get; set; }
    /// 台词本里带具体内容（文件名、会议名、游戏名）的句子能不能用
    public bool BookDetails { get; set; }
    /// 每种事上次从台词本里说的那句（尽量不重样）
    readonly Dictionary<LineKey, string> lastBookLine = [];

    /// 要说的一句，和它是不是台词本里的
    readonly record struct Spoken(string Text, bool AsIs);

    /// 这件事说什么：台词本里有能用的就用，没有就用内置的
    Spoken Choose(LineKey k, string[] builtin, Cue cue, Dictionary<LinePlaceholder, string> values)
    {
        if (LineBook is { } b && b.Pick(k, cue, values, BookDetails, lastBookLine.GetValueOrDefault(k)) is { } s)
        {
            lastBookLine[k] = s;
            return new Spoken(s, true);
        }
        return new Spoken(cue.Line(builtin), false);
    }

    void Emit(Spoken s, double d) => Emit(s.AsIs ? new PetEffect.SayAsIs(s.Text, d) : new PetEffect.Say(s.Text, d));

    /// 这项联动被关掉了：它带来的状态都悄悄收起来（不说话）
    public void Forget(PetLink l)
    {
        switch (l)
        {
            case PetLink.Heat: Hot = false; break;
            case PetLink.Battery: LowPower = false; break;
            case PetLink.Pomodoro:
                if (CurrentActivity == Activity.Reading) CurrentActivity = null;
                if (pausedActivity == Activity.Reading) pausedActivity = null;
                returnTo = null;
                break;
            case PetLink.Typing:
                if (CurrentActivity == Activity.Typing) CurrentActivity = null;
                if (pausedActivity == Activity.Typing) pausedActivity = null;
                break;
            case PetLink.Downloads:
                if (held?.Prop is Prop.File) held = null;
                fetch = null;
                break;
            case PetLink.Calendar:
                if (held?.Prop is Prop.Sign) { held = null; ResumeActivity(); }
                break;
        }
    }

    /// 先放下手上的事（会议提醒、开会），记着之后接着做
    void SetAsideActivity()
    {
        if (CurrentActivity is { } a) pausedActivity = a;
        CurrentActivity = null;
    }

    /// 放下牌子 / 开完会：接着做原来的事（看书的走回屏幕下角，打字的就地坐下）
    void ResumeActivity()
    {
        if (pausedActivity is not { } p) return;
        pausedActivity = null;
        if (CurrentActivity != null || HoldingSign) return;
        CurrentActivity = p;
        if (p == Activity.Reading) returnTo = focusX ?? FocusSpot(0);
    }

    /// 专注时坐在哪：离它近的那个屏幕下角，几只的话往里排开
    double FocusSpot(int index)
    {
        double step = 110 + index * 95.0;
        return lastFeetX < lastArea.MidX ? Math.Min(lastArea.MinX + step, lastArea.MidX) : Math.Max(lastArea.MaxX - step, lastArea.MidX);
    }

    /// 取快递：先跑到屏幕边上，叼起文件，再回到原来的地方
    sealed record Fetch(Prop Prop, double Back, Spoken? Line, bool Returning);
    Fetch? fetch;
    /// 正在跑去取快递 / 叼着回来（自测用）
    public bool IsFetching => fetch != null;

    /// 到了屏幕边：叼起来往回走；回到了（或者半路被打断）：放在身边说一声
    void FetchStep(bool arrived)
    {
        if (fetch is not { } f) return;
        if (arrived && !f.Returning)
        {
            held = (f.Prop, T + FileHoldTime);
            fetch = f with { Returning = true };
            Emit(new PetEffect.Hop(220));
            Goal = new WalkGoal.Wander(f.Back);
            SetMode(PetMode.Walking);
            return;
        }
        fetch = null;
        if (held?.Prop != f.Prop) held = (f.Prop, T + FileHoldTime);
        if (arrived) SetMode(PetMode.Happy, 1.6);
        if (f.Line is { } l) Emit(l, 3.2);
        nextHungry = Math.Max(nextHungry, T + 10);   // 「文件到啦」别马上被「肚子饿」盖掉
    }

    /// 举着会议牌子（这时不念叨别的、不乱跑）
    bool HoldingSign => held?.Prop is Prop.Sign;

    /// 叼来的文件放多久（点了就收）
    public const double FileHoldTime = 60.0;
    /// 会议牌子举多久（点一下表示知道了）
    public const double SignHoldTime = 90.0;

    // MARK: 用户操作

    /// 在听你说话（聊天框开着）：站着不走、不去躲边、不睡觉、不主动念叨
    public bool Listening { get; private set; }

    /// 回应你的操作：免打扰时也说
    void Replying(Action a)
    {
        replying = true;
        try { a(); } finally { replying = false; }
    }

    /// 打开聊天框：躲着的出来、睡着的醒来、走着的停下
    public void StartListening() => Replying(() =>
    {
        Listening = true;
        Interacted();
        if (Mode == PetMode.Sleeping) Wake(Text.One("pet.listening"));
        else if (Mode is PetMode.Walking or PetMode.Rolling) SetMode(PetMode.Idle, 3);
    });

    /// 聊天框关了：接着自己玩（从现在起重新算多久没理它）
    public void StopListening()
    {
        Listening = false;
        lastInteract = T;
    }

    /// 用户和桌宠有互动：重新计时；如果躲着就出来
    public void Interacted()
    {
        lastInteract = T;
        if (Mode == PetMode.Walking && Goal is WalkGoal.Dock) SetMode(PetMode.Idle, 1);
        if (Mode == PetMode.Docked) Undock();
    }

    public void Celebrate()
    {
        Interacted();
        SetMode(PetMode.Happy, 2.4);
        Emit(new PetEffect.Burst("💗", 4, 22, 60));
    }

    public void ToggleSleep() => Replying(() =>
    {
        Interacted();
        // 还在空中：不能在半空睡着，记下来，落稳了再睡；再按一次就算了
        if (Mode is PetMode.Falling or PetMode.Dragging)
        {
            SleepAfterLanding = !SleepAfterLanding;
            if (SleepAfterLanding) Say(Text.One("pet.sleepAfterLanding"), 1.6);
            return;
        }
        if (Mode == PetMode.Sleeping) Wake(Text.One("pet.wokenByMenu")); else Sleep(manual: true);
    });

    public void ToggleHide() => Replying(() =>
    {
        if (IsHidden) { Interacted(); Say(Text.One("pet.comeOut")); } else GoDock();
    });

    /// 召回到屏幕中间（身体由外面直接放过去，这里只管状态）
    public void Recall() => Replying(() =>
    {
        lastInteract = T;
        ManualSleep = false;
        SetMode(PetMode.Falling);
        Say(Text.One("pet.recalled"));
    });

    public void Petted() => Replying(() =>
    {
        Interacted();
        Stats.TimesPetted += 1;
        Stats.Affection = Math.Min(100, Stats.Affection + 2 * Personality.AffectionScale());
        if (Mode == PetMode.Sleeping)
        {
            if (ManualSleep) { Say(Text.One("pet.pettedManualSleep")); return; }
            Wake(Text.One("pet.pettedAwake"));
        }
        if (fetch != null && Mode == PetMode.Walking)
        {
            // 正在取快递：开心一下，脚不停
            Emit(new PetEffect.Burst("💗", 2, 20, 55));
            Say(Text.One(fetch.Returning ? "pet.fetchReturning" : "pet.fetchGoing"), 1.4);
            return;
        }
        SetMode(PetMode.Happy, 2.2);
        Emit(new PetEffect.Burst("💗", 3, 22, 60));
        Say(Pick(Personality.PetLines()));
    });

    public void FoodSpawned() => Replying(() =>
    {
        Interacted();
        if (Mode == PetMode.Sleeping) Wake(Text.One("pet.foodWakes")); else Say(Text.One("pet.foodSpotted"));
    });

    /// 吃到一份食物（自己走过去吃的，或者被直接喂到嘴边）
    public void Ate(bool handFed, string? beat = null) => Replying(() =>
    {
        if (handFed) ManualSleep = false;
        Racing = false;
        bool wasHungry = Hunger < 25;
        Hunger = Math.Min(100, Hunger + 35);
        Stats.FoodsEaten += 1;
        Stats.Affection = Math.Min(100, Stats.Affection + (handFed ? 3 : 1) * Personality.AffectionScale());
        SetMode(PetMode.Eating, 1.8);
        Emit(new PetEffect.Squash(-1.5));
        Emit(new PetEffect.Burst("✨", 3, 16, 40));
        if (beat is { } rival && !handFed) Say(Pick(Personality.WinLines(rival)), 1.5);
        else if (wasHungry) Say(Text.One("pet.ateStarving"));
        else if (Hunger >= 99) Say(Text.One("pet.ateFull"));
        else Say(Pick((handFed ? Text.Lines("pet.handFed") : []).Concat(Personality.EatLines()).ToArray()));
    });

    /// 有文件拖到它身上（on）/ 拖走了（off）
    public void FileHover(bool on) => Replying(() =>
    {
        if (on)
        {
            Interacted();
            if (Mode != PetMode.Dragging && Mode != PetMode.Excited)
            {
                SetMode(PetMode.Excited);
                Say(Text.One("pet.fileHover"), 5);
            }
        }
        else if (Mode == PetMode.Excited)
        {
            SetMode(PetMode.Idle, 1.5);
            Emit(new PetEffect.HideBubble());
        }
    });

    /// 吃掉了 n 个文件（已经移到回收站）；n == 0 表示一个都没吃成
    public void AteFiles(int n) => Replying(() =>
    {
        if (n > 0)
        {
            SetMode(PetMode.Eating, 2.0);
            Emit(new PetEffect.Squash(-2));
            Hunger = Math.Min(100, Hunger + 5.0 * n);
            Stats.FilesEaten += n;
            Emit(new PetEffect.Burst("📄", Math.Min(n, 4), 18, 40));
            Say(Text.One("pet.ateFiles", ("个数", $"{n}")), 4);
        }
        else
        {
            SetMode(PetMode.Idle, 1.5);
            Say(Text.One("pet.cannotEat"));
        }
    });

    // MARK: 同伴

    /// 碰到同伴：先停下来，delay 秒后挥手打招呼（reply = 回应对方的招呼）。
    /// 正忙着（吃、睡、被拎着、躲着、去吃东西、去挨着睡……）就不理。返回是否会打招呼
    public bool Meet(string name, double delay = 0, bool reply = false)
    {
        // 举着会议牌子赶去屏幕中间：不停下来打招呼
        if (!CanMeet(Mode, Goal) || greetAt != null || HoldingSign || CurrentActivity != null || fetch != null) return false;
        greetName = name; greetReply = reply;
        greetAt = T + delay;
        SetMode(PetMode.Idle, delay + 1.8);
        return true;
    }

    /// 什么状态下有空和同伴打招呼：站着、坐着、随便走走
    public static bool CanMeet(PetMode mode, WalkGoal goal) => mode switch
    {
        PetMode.Idle or PetMode.Sitting => true,
        PetMode.Walking => goal is WalkGoal.Wander,
        _ => false,
    };

    /// 它要去吃的那份被同伴吃掉了（handFed = 是你喂给同伴的）。
    /// 挤在吃的那只身上（eaterX 离 feetX 很近）就先退开一步，退到了再嘟囔
    public void LostFood(string to, bool handFed, double feetX = 0, double? eaterX = null)
    {
        if (!(Mode == PetMode.Walking && Goal is WalkGoal.Food)) return;
        Racing = false;
        Emit(new PetEffect.Squash(-1.2));
        Emit(new PetEffect.Burst(handFed ? "😤" : "💢", 1, 20, 40));
        string line = handFed ? Pick(Text.Lines("pet.unfair", ("名字", to))) : Pick(Personality.LostFoodLines(to));
        if (eaterX is { } ex && Math.Abs(ex - feetX) < 90)
        {
            Goal = new WalkGoal.Wander(feetX + (feetX < ex ? -1 : 1) * BackOff);
            SetMode(PetMode.Walking);
            pendingSay = (T + 2.5, line);       // 退开了就说（最多等 2.5 秒）
        }
        else
        {
            SetMode(PetMode.Idle, 1.5);
            Say(line);
        }
    }

    /// 抢输了退开多远
    public const double BackOff = 110;

    void Wave()
    {
        SetMode(PetMode.Happy, 1.6);
        Emit(new PetEffect.Burst("👋", 1, 22, 40));
        Say(greetReply ? Pick(Personality.ReplyLines()) : Pick(Personality.GreetLines(greetName)), 2.2);
    }

    void GoSnuggle(double x)
    {
        Goal = new WalkGoal.Snuggle(x);
        SetMode(PetMode.Walking);
    }

    // MARK: 拖拽

    public void BeginDrag()
    {
        wasSleeping = Mode == PetMode.Sleeping;
        wasDocked = Mode == PetMode.Docked;
        lastInteract = T;
        SetMode(PetMode.Dragging);
    }

    public void Released(ReleaseOutcome r) => Replying(() =>
    {
        switch (r)
        {
            case ReleaseOutcome.Poke:
                if (held is { } h)
                {
                    // 点一下：文件 → 在文件夹里显示；牌子 → 知道啦
                    held = null;
                    if (h.Prop is Prop.File f) { Emit(new PetEffect.RevealFile(f.Path)); Say(Text.One("pet.revealFile"), 1.6); }
                    else { Say(Text.One("pet.signSeen"), 1.8); ResumeActivity(); }
                    Emit(new PetEffect.Hop(300)); SetMode(PetMode.Falling);
                }
                else if (wasDocked)
                {
                    // 点一下躲着的它：自己从边上滑出来
                    Undock();
                    SetMode(PetMode.Idle, 2);
                    Say(Pick(Text.Lines("pet.pokedDocked")));
                }
                else if (wasSleeping)
                {
                    Wake(Text.One("pet.pokedAsleep"));
                    Emit(new PetEffect.Hop(300));
                    SetMode(PetMode.Falling);
                }
                else
                {
                    Emit(new PetEffect.Hop(420));
                    SetMode(PetMode.Falling);
                    Emit(new PetEffect.Squash(-2.5));
                    Say(Pick(Personality.PokeLines()));
                }
                break;
            case ReleaseOutcome.DockedAtEdge:
                SetMode(PetMode.Docked);
                Say(Pick(Text.Lines("pet.docked")), 1.8);
                break;
            case ReleaseOutcome.Flung:
                SetMode(PetMode.Falling);
                Say(Pick(Text.Lines("pet.flung")), 1.5);
                break;
            case ReleaseOutcome.Thrown t:
                SetMode(PetMode.Falling);
                if (t.Speed > 1400) Say(Pick(Text.Lines("pet.thrown")));
                break;
        }
    });

    // MARK: 身体的反馈

    public void Handle(BodyEvent e)
    {
        switch (e)
        {
            case BodyEvent.Landed l:
                if (l.Impact > 1700) Replying(() => Say(Pick(OuchLines)));
                if (l.Settled)
                {
                    if (SleepAfterLanding) { SleepAfterLanding = false; Sleep(manual: true); }
                    else SetMode(PetMode.Idle, Rand(1, 2.5));
                }
                break;
            case BodyEvent.Arrived:
                if (fetch != null && Mode == PetMode.Walking)
                    FetchStep(arrived: true);
                else if (Mode == PetMode.Walking && Goal is WalkGoal.Snuggle)
                {
                    // 走到同伴旁边了：挨着睡。你在的时候只是打个盹
                    Sleep(manual: false, Pick(Personality.SnuggleLines()));
                    Snuggling = true;
                    Emit(new PetEffect.Burst("💞", 2, 18, 45));
                    if (!UserAway) NapUntil = T + Rand(20, 40);
                }
                else SetMode(PetMode.Idle, Rand(1.5, 4));
                break;
            case BodyEvent.ReachedFood:
                break;   // 由外面把食物拿走后调用 Ate(handFed:)
            case BodyEvent.Docked:
                SetMode(PetMode.Docked);
                break;
            case BodyEvent.LostGround:
                SetMode(PetMode.Falling);
                break;
        }
    }

    // MARK: 自测用

    /// 直接切到某个动作（自测里摆姿势、让它走到某处用）
    public void Force(PetMode m, double duration = 5, WalkGoal? goal = null)
    {
        if (goal != null) Goal = goal;
        lastInteract = T;
        SetMode(m, duration);
    }

    // MARK: 内部

    void SetMode(PetMode m, double duration = 0)
    {
        if (m != Mode) Variant = (int)(variantRng.Next() % 2);   // 单独的随机数，不打乱主随机序列
        if (m != PetMode.Sleeping) Snuggling = false;
        Mode = m; ModeTime = 0; ModeDuration = duration;
    }

    readonly FreeChoices recent = new();

    void DecideNext(BrainInput i)
    {
        var p = Personality;
        // 旁边有同伴在睡觉：按性格去挨着它睡
        if (i.SleepSpot is { } s && Rand() < p.SnuggleChance())
        {
            GoSnuggle(s);
            if (Rand() < 0.4) Say(Pick(Text.Lines("pet.snuggleGo")), 1.6);
            return;
        }
        double r = Rand();
        if (r < p.WanderChance())
        {
            if (i.Span == null && i.JumpTarget is { } target && Rand() < p.ClimbChance())
            {
                // 旁边有个窗口，跳上去玩
                Emit(new PetEffect.Jump(target));
                SetMode(PetMode.Falling);
                if (Rand() < 0.4) Say(Pick(Text.Lines("pet.climb")), 1.4);
                return;
            }
            PerformFreeChoice(Rand() < p.RollChance() ? PetMode.Rolling : PetMode.Walking, i);
        }
        else if (r < p.WanderChance() + p.NapChance())
        {
            // 慵懒的：发着呆就睡着了，过一会儿自己醒
            Sleep(manual: false, Text.One("pet.napStart"));
            NapUntil = T + Rand(15, 30);
        }
        else
        {
            double q = Rand();
            var choice = q < p.SitChance() ? PetMode.Sitting
                : q < p.SitChance() + p.LieChance() ? PetMode.Lying
                : q < p.SitChance() + p.LieChance() + p.StretchChance() ? PetMode.Stretching
                : PetMode.Idle;
            PerformFreeChoice(choice, i);
            if (r > 1 - p.ChatChance()) Say(Pick(p.IdleLines()));
        }
    }

    // 回退不重新抽签。确定实际动作后才消耗目标或时长的随机数。
    void PerformFreeChoice(PetMode proposed, BrainInput i)
    {
        var action = recent.Accept(proposed, T);
        switch (action)
        {
            case PetMode.Walking:
            case PetMode.Rolling:
                bool rolling = action == PetMode.Rolling;
                Goal = new WalkGoal.Wander(WanderTarget(i, rolling ? (140, 300) : (60, 380), stayOnSpan: rolling));
                SetMode(action);
                break;
            case PetMode.Sitting: SetMode(action, Rand(Personality.RestRange())); break;
            case PetMode.Lying: SetMode(action, Rand(Personality.RestRange()) * 1.3); break;
            case PetMode.Stretching: Stretch(); break;
            default: SetMode(PetMode.Idle, Rand(Personality.IdleRange())); break;
        }
    }

    /// 随便走走 / 滚一滚的目的地。站在窗口顶上时一般只在这条边上走，偶尔走过头掉下去
    double WanderTarget(BrainInput i, (double Lo, double Hi) distance, bool stayOnSpan)
    {
        double d = Rand(distance) * (Rand() < 0.5 ? -1 : 1);
        double lo = i.Area.MinX + 60, hi = i.Area.MaxX - 60;
        if (i.Span is { } s && (stayOnSpan || Rand() > 0.15))
        {
            lo = Math.Max(lo, s.Lo + 24); hi = Math.Min(hi, s.Hi - 24);
            if (lo > hi) return i.FeetX;
        }
        double x = i.FeetX + d;
        if (x < lo || x > hi) x = i.FeetX - d;      // 往这边走不了就往另一边
        return Math.Min(Math.Max(x, lo), hi);
    }

    /// 坐够了 / 躺够了：起来，躺久了伸个懒腰
    void GetUp()
    {
        if (Mode == PetMode.Lying && Rand() < 0.6 && recent.CanStretch(T))
        {
            recent.Accept(PetMode.Stretching, T);
            Stretch();
        }
        else SetMode(PetMode.Idle, Rand(1, 2.5));
    }

    void StretchNow() => SetMode(PetMode.Stretching, StretchLength);

    void Stretch()
    {
        SetMode(PetMode.Stretching, StretchLength);
        if (Rand() < 0.3) Say(Pick(Text.Lines("pet.stretch")), 1.6);
    }

    void GoToFood()
    {
        Goal = new WalkGoal.Food();
        SetMode(PetMode.Walking);
    }

    void GoDock()
    {
        if (Mode is PetMode.Dragging or PetMode.Falling) return;
        ManualSleep = false;
        Goal = new WalkGoal.Dock();
        SetMode(PetMode.Walking);
        Emit(new PetEffect.ChooseDockSide());
    }

    void Undock()
    {
        Emit(new PetEffect.Undock());
        if (Mode == PetMode.Docked) SetMode(PetMode.Idle, 1.5);
    }

    void Sleep(bool manual, string? line = null)
    {
        ManualSleep = manual;
        NapUntil = null;
        SetMode(PetMode.Sleeping);
        nextZ = T + 0.5;
        Say(line ?? Text.One("pet.goodnight"), 2);
    }

    void Wake(string line)
    {
        ManualSleep = false;
        NapUntil = null;
        SetMode(PetMode.Stretching, StretchLength);   // 睡醒先伸个懒腰
        Emit(new PetEffect.Squash(-1.5));
        Say(line);
    }

    /// 免打扰时只回应你的操作（replying），自己不主动说话
    void Say(string s, double duration = 2.8)
    {
        if (Quiet && !replying) return;
        Emit(new PetEffect.Say(s, duration));
    }

    void Emit(PetEffect e) => outbox.Add(e);
    double Rand() => rng.NextDouble();
    double Rand(double lo, double hi) => rng.NextDouble(lo, hi);
    double Rand((double Lo, double Hi) r) => rng.NextDouble(r);
    string Pick(IReadOnlyList<string> a) => rng.Pick(a)!;
}

// MARK: - 摸头检测

/// 鼠标在头上来回滑动 = 摸头。来回换方向比一直往一个方向划更容易触发
public sealed class RubDetector
{
    double rub, dir;
    PointD last;

    /// onHead：鼠标在头上、没按键、没在拖。返回 true = 刚完成一次摸头
    public bool Update(PointD m, bool onHead, double dt)
    {
        if (onHead)
        {
            double dx = m.X - last.X;
            if (Math.Abs(dx) > 0.5)
            {
                rub += Math.Abs(dx);
                double d = dx > 0 ? 1 : -1;
                if (d != dir) { rub += 12; dir = d; }
            }
        }
        rub = Math.Max(0, rub - 110 * dt);
        last = m;
        if (rub > 280) { rub = 0; return true; }
        return false;
    }
}
