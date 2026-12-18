using SkiaSharp;
using Tufty.Core;

namespace Tufty.Stage;

/// 舞台：管理桌面上的**所有**桌宠和食物。照着 Mac 版 Sources/PetStage/Stage.swift 翻的。
///
/// - 统一驱动每一帧（Step 一帧调一次：先算食物，再让每只桌宠走一帧）
/// - 食物是大家共享的：谁离得近谁去吃，被拖到谁身上就喂谁
/// - EventBus 上的事件（电脑上发生的事）广播给每一只
/// - 鼠标跟班：最多一只去当跟班（桌面上的窗口收起来，缩小了跟着鼠标跑）
public sealed class Stage : IDisposable
{
    readonly IDesktop desk;
    readonly List<PetActor> actors = [];
    readonly List<FoodItem> foods = [];
    public IReadOnlyList<PetActor> Actors => actors;

    /// 右键某只桌宠：弹菜单（App 接）
    public Action<PetActor, Vec>? MenuOpener;
    /// 双击桌宠：打开聊天框（App 接）
    public Action<PetActor>? ChatOpener;
    /// 今天的小事发生了一次（喂文件、摸头、下载……）：App 记下来，聊天时告诉模型
    public Action<DayTally.Kind, int>? OnTally;
    /// 点了叼来的文件：在文件夹里显示。自测换成只记下来
    public Action<string> RevealFileAction = _ => { };
    /// 免打扰变了（托盘、设置页显示用）
    public Action<QuietReason?>? OnQuietChange;

    bool autoHide = true;
    public bool AutoHide
    {
        get => autoHide;
        set { autoHide = value; foreach (var a in actors) a.AutoHide = value; }
    }
    double petScale = 1;
    /// 桌宠大小（设置页），所有桌宠一起变
    public double PetScale
    {
        get => petScale;
        set { petScale = PetSize.Clamp(value); foreach (var a in actors) a.SetScale(petScale); Tagalong?.SetScale(TagScale); }
    }
    ReminderFrequency reminders = ReminderFrequency.Normal;
    /// 提醒频率（设置页）：饿了多久念叨一次
    public ReminderFrequency Reminders
    {
        get => reminders;
        set { reminders = value; foreach (var a in actors) a.Reminders = value; }
    }
    bool windowPlay = true;
    /// 在别的窗口顶上玩（设置页「在窗口上玩」）。关掉后站在窗口上的会掉下来
    public bool WindowPlay
    {
        get => windowPlay;
        set { windowPlay = value; if (!value) Platforms = []; }
    }
    /// 现在能站的窗口顶边（定时读一次窗口位置）
    public IReadOnlyList<Platform> Platforms { get; private set; } = [];
    double lastPlatformPoll = double.NegativeInfinity;
    /// 自测：自己开的测试窗口也当成别的 App 的窗口
    public HashSet<nint> TestPlatformWindows = [];

    /// 全部隐藏（只剩托盘图标）：窗口都拿走，每帧更新也停掉（不占 CPU），电脑上的事件也不理
    public bool IsConcealed { get; private set; }
    /// 隐藏期间你离开 / 回来了：最后一次是哪个。显示时补告诉它们（不然睡着的会一直以为你不在）
    PetEvent? missedPresence;
    /// 电脑正在睡眠（合盖、休眠）
    public bool SystemAsleep { get; private set; }

    // 电脑联动的状态
    /// 派谁去（冷却、只派一只还是大家）
    readonly Dispatcher dispatcher = new();
    /// 每项联动被关掉过几次：排队晚到的那几只发现关过（哪怕又打开了）就不去了
    readonly Dictionary<PetLink, int> linkGeneration = [];
    /// 免打扰：全屏、开会、专注时自己不出声
    public QuietState Quiet { get; } = new();
    /// 这项联动开着吗（设置里的开关，App 装上）。关着的事件直接丢掉
    public Func<PetLink, bool> LinkEnabled = _ => true;
    bool quietInFullscreen = true;
    /// 「全屏时安静」开着吗（设置里的开关）
    public bool QuietInFullscreen
    {
        get => quietInFullscreen;
        set { quietInFullscreen = value; if (!value) SetQuiet(QuietReason.Fullscreen, false); }
    }
    /// 最前面的 App 正全屏着
    public bool FullscreenNow { get; private set; }
    /// 自测：假装现在是全屏（null = 真的去看）
    public bool? TestFullscreen;
    double lastFullscreenCheck = double.NegativeInfinity;
    /// 晚一点再做的事（几只一起反应时一只比一只晚）
    readonly List<(double At, Action Do)> later = [];

    double lastTS = -1;
    readonly EventBus bus;

    // MARK: 鼠标跟班

    /// 跟着指针跑的那只（最多一只）
    public TagalongActor? Tagalong { get; private set; }
    /// 当跟班的那只（它桌面上的窗口收起来了）
    public PetActor? Follower { get; private set; }
    TagalongSize tagalongSize = TagalongSize.Medium;
    /// 跟班多大（设置页）
    public TagalongSize TagalongSize
    {
        get => tagalongSize;
        set { tagalongSize = value; Tagalong?.SetScale(TagScale); }
    }
    double TagScale => petScale * tagalongSize.Factor();
    /// 自测：换成编好的指针路线（null = 真鼠标）
    public Func<IPointerSource>? TagalongPointer;

    /// 让某只去当跟班（null = 不要跟班）。换人时原来那只从跟班的位置掉回桌面；
    /// 新的那只从它在桌面上的位置出发，跑到指针旁边
    public void SetFollower(PetActor? a)
    {
        if (a == Follower) return;
        if (Follower is { } old)
        {
            var p = Tagalong?.Feet ?? old.Feet;
            SetTagalong(null);
            Follower = null;
            old.StopFollowing(p);
        }
        if (a == null || !actors.Contains(a)) return;
        var t = new TagalongActor(this, desk, a.PetID, a.Head, TagScale, TagalongPointer?.Invoke(), a.Style, a.Shirt, a.Skin, a.BodyImage, a.Face, a.BodyFace);
        t.SetOutfit(a.Outfit);
        t.Place(a.Feet);
        Follower = a;
        a.StartFollowing(t);
        SetTagalong(t);
    }

    void SetTagalong(TagalongActor? t)
    {
        if (t == Tagalong) return;
        Tagalong?.Dispose();
        Tagalong = t;
        SyncTagalong();
    }

    /// 跟班现在该不该露面：全部藏起来、全屏、开视频会议（可能在共享屏幕）时都先不跟
    public bool TagalongPaused => IsConcealed || FullscreenNow || Quiet.Reasons.Contains(QuietReason.Meeting);

    void SyncTagalong()
    {
        if (Tagalong is not { } t) return;
        if (TagalongPaused) t.Hide(); else if (!t.Shown) t.Show();
    }

    /// 桌面上的（不算当跟班的那只）
    public IEnumerable<PetActor> DeskActors => actors.Where(a => !a.IsFollowing);

    public Stage(EventBus bus, IDesktop desk)
    {
        this.bus = bus;
        this.desk = desk;
        UpdateGround();
        bus.Subscribe(e =>
        {
            if (IsConcealed)
            {
                if (e is PetEvent.UserAway or PetEvent.UserBack) missedPresence = e;   // 深夜催睡这种过了就算了
                return;
            }
            if (e is PetEvent.Computer c) { Dispatch(c.Happening); return; }
            foreach (var a in actors.ToList()) a.Handle(e);
        });
    }

    // MARK: 桌宠上场 / 下场

    /// 放一只桌宠到桌面上。dropIn = 从屏幕上方掉下来（运行中新加的）；否则在地面附近出现（启动时）
    public PetActor Add(Guid? id, string name, SKImage? head, PetStyle style, bool dropIn = false, Rgb? shirt = null, Rgb? skin = null, SKImage? body = null, FaceFrames? face = null, FaceFrames? bodyFace = null)
    {
        // 同一只不放两份（Mac 审计加的）
        if (id != null && Actor(id) is { } existing) return existing;
        var a = new PetActor(this, desk, id, name, head, style, shirt, skin, body, face, bodyFace)
        {
            AutoHide = autoHide,
            Reminders = reminders,
            Quiet = Quiet.IsQuiet,
        };
        a.SetScale(petScale);
        if (IsConcealed) a.Conceal();
        actors.Add(a);
        var screen = MainScreen;
        var vf = screen.Visible;
        var xs = Spread(actors.Count, vf, screen.Scale);
        a.Start(new Vec(xs[^1], dropIn ? vf.MaxY - 220 * screen.Scale : vf.MinY + 260 * screen.Scale));
        return a;
    }

    public void Remove(PetActor a)
    {
        if (a == Follower) SetFollower(null);
        a.Stop();
        actors.Remove(a);
        a.Dispose();
    }

    public PetActor? Actor(Guid? id) => actors.FirstOrDefault(a => a.PetID == id);

    /// n 只桌宠在屏幕上排开的位置：以中间为中心，间隔 180 点，超出屏幕就挤一挤
    public static List<double> Spread(int n, Box area, double px = 1)
    {
        if (n <= 0) return [];
        double usable = area.Width - 200 * px;
        double gap = n > 1 ? Math.Min(180 * px, usable / (n - 1)) : 0;
        return Enumerable.Range(0, n).Select(i => area.MidX + (i - (n - 1) / 2.0) * gap).ToList();
    }

    ScreenInfo MainScreen => Ground.FirstOrDefault(s => s.Primary) ?? Ground[0];

    /// 桌宠眼里的屏幕：按任务栏（自动隐藏让出一条）和全屏调过的可用区域（见 Ground.Adjust）
    public IReadOnlyList<ScreenInfo> Ground { get; private set; } = [];
    /// 正全屏着的那块屏幕（地面落到屏幕底边）
    nint? fullscreenScreen;

    /// 重新算一遍桌宠眼里的屏幕（屏幕变了、任务栏变了、进出全屏）
    void UpdateGround() => Ground = global::Tufty.Stage.Ground.Adjust(desk.Screens, desk.Taskbar, fullscreenScreen);

    // MARK: 全体操作

    /// 隐藏 / 显示全部桌宠。隐藏时地上的食物也收走
    public void SetConcealed(bool on)
    {
        if (on == IsConcealed) return;
        IsConcealed = on;
        if (on)
        {
            foreach (var f in foods) { f.Remove(); f.Dispose(); }
            foods.Clear();
            foreach (var a in actors) a.Conceal();
        }
        else
        {
            lastTS = -1;
            foreach (var a in actors) a.Unconceal();
            if (missedPresence is { } e) foreach (var a in actors) a.Handle(e);
        }
        missedPresence = null;
        SyncTagalong();
    }

    /// 接上 / 拔掉显示器、改分辨率、任务栏挪了：跑到已经不存在的屏幕上的桌宠叫回主屏幕
    public void ScreensChanged()
    {
        UpdateGround();
        var screens = Ground.Select(s => s.Visible).ToList();
        var main = MainScreen;
        var home = new Vec(main.Visible.MidX, main.Visible.MaxY - 220 * main.Scale);
        // 窗口为气泡和透明边距预留了空间。拔屏后只有身体仍在屏内才算可见。
        foreach (var a in DeskActors)
        {
            var body = a.BodyFrame;
            bool visible = a.IsHidden ? screens.Any(s => s.Intersect(body) != null) : IsVisible(body, screens);
            a.ScreensChanged(visible, home);
        }
    }

    /// 电脑要睡了：睡着的这段时间按「不在桌面上」算（每小时饿 25，最多饿到 20），和 App 关着时一样
    public void WillSleep()
    {
        if (SystemAsleep) return;
        SystemAsleep = true;
        foreach (var a in actors) if (!a.IsConcealed) a.FreezeStats();
    }

    public void DidWake()
    {
        if (!SystemAsleep) return;
        SystemAsleep = false;
        lastTS = -1;
        foreach (var a in actors) if (!a.IsConcealed) a.CatchUpStats();
    }

    /// 非躲边状态下，身体在某一块屏幕上至少露出 30 × 30 像素。
    public static bool IsVisible(Box window, IReadOnlyList<Box> screens) =>
        screens.Any(s => s.Intersect(window) is { } i && i.Width >= 30 && i.Height >= 30);

    public void RecallAll()
    {
        var main = MainScreen;
        var vf = main.Visible;
        var deskOnes = DeskActors.ToList();
        foreach (var (a, x) in deskOnes.Zip(Spread(deskOnes.Count, vf, main.Scale)))
            a.Recall(new Vec(x, vf.MaxY - 220 * main.Scale));
    }

    public bool AllHidden => DeskActors.Any() && DeskActors.All(a => a.IsHidden);

    /// 全部躲起来；如果已经全躲着了，就全部出来
    public void ToggleHideAll()
    {
        bool hide = !AllHidden;
        foreach (var a in DeskActors) if (a.IsHidden != hide) a.ToggleHide();
    }

    /// 全部躲到边上 / 全部出来玩（已经是这样的不动）
    public void SetAllDocked(bool hide)
    {
        foreach (var a in DeskActors) if (a.IsHidden != hide) a.ToggleHide();
    }

    // MARK: 食物

    static readonly string[] Snacks = ["🍙", "🍰", "🍓", "🍗", "🍩", "🧋", "🍜"];

    /// 在某只桌宠旁边掉一份食物；null = 随便挑一只
    public void SpawnFood(PetActor? near = null)
    {
        if (IsConcealed || actors.Count == 0) return;
        var deskOnes = DeskActors.ToList();
        var a = near ?? (deskOnes.Count > 0 ? deskOnes[Random.Shared.Next(deskOnes.Count)] : Follower);
        if (a == null) return;
        // 跟班（或者只剩跟班）：直接喂，不掉食物
        if (a.IsFollowing) { a.FeedDirectly(); return; }
        var p = a.FoodDropPoint();
        SpawnFood(p, Snacks[Random.Shared.Next(Snacks.Length)]);
        a.NoticeFood();
    }

    /// 自测用：在指定的地方掉一份
    public void SpawnFood(Vec p, string emoji = "🍙")
    {
        if (IsConcealed) return;
        var px = Screens.At(Ground, p).Scale;
        foods.Add(new FoodItem(this, desk, Emoji.Image(emoji, 96), p, px));
    }

    /// 自测用：忘掉谁和谁最近打过招呼
    public void ForgetMeetings() { lastPairMet.Clear(); lastPetMet.Clear(); }
    /// 自测用：地上还有几份
    public int FoodCount => foods.Count;
    public IReadOnlyList<FoodItem> Foods => foods;

    /// 地上可以吃的食物（没被拿着、已经落地）
    internal List<FoodItem> EdibleFoods => foods.Where(f => f.OnGround && !f.Held).ToList();

    void RemoveFood(FoodItem f)
    {
        foods.Remove(f);
        f.Remove();
        f.Dispose();
    }

    /// 和 a 抢同一份的同伴（正往那儿跑的）
    internal PetActor? Rival(FoodItem f, PetActor a) =>
        actors.FirstOrDefault(o => o != a && o.TargetFood == f && o.Racing && o.Mode == PetMode.Walking);

    /// 食物被吃掉：本来也要去吃这份的同伴（离得不远的）会不高兴
    internal void FoodEaten(FoodItem f, PetActor eater, bool handFed)
    {
        foreach (var a in actors.ToList())
            if (a != eater && a.TargetFood == f && Math.Abs(a.Feet.X - f.Pos.X) < 500 * f.Px) a.LostFood(eater, handFed);
        RemoveFood(f);
    }

    /// 把食物拖到某只桌宠身上松手 = 亲手喂它
    internal void FoodReleased(FoodItem f)
    {
        for (int i = actors.Count - 1; i >= 0; i--) if (actors[i].TryHandFeed(f)) return;
        // 没喂给谁：放在屏幕里（离边 60 点），桌宠走得过去（Mac 审计加的）
        if (Ground.Count == 0) return;
        var area = Screens.At(Ground, f.Pos).Visible;
        double m = 60 * f.Px;
        f.Pos = f.Pos with { X = Math.Clamp(f.Pos.X, area.MinX + m, Math.Max(area.MinX + m, area.MaxX - m)) };
        f.Render();
    }

    // MARK: 给桌宠用的

    internal void Tally(DayTally.Kind k, int n) => OnTally?.Invoke(k, n);
    internal void RevealFile(string path) => RevealFileAction(path);
    internal void ShowMenu(PetActor a, Vec at) => MenuOpener?.Invoke(a, at);
    internal void OpenChat(PetActor a) => ChatOpener?.Invoke(a);

    // MARK: 每帧

    /// 帧率：平时 60；全部安静时降到 30（和 Mac 一样）；连 emoji、气泡都没在动时 15。鼠标一靠近、有东西动起来，下一帧就回到 60
    public bool Calm { get; private set; }
    public bool Still { get; private set; }
    /// 不算跟班的话，桌面上是不是都安静着
    bool calmBeforeTag, skipParity;
    double skippedDT;

    /// 走一帧（FrameLoop 每帧调）。返回下一帧想要的帧率
    public double Step(double now)
    {
        // 全部隐藏、电脑睡着：没东西要画，一秒只醒两次（快捷键、菜单是系统消息，照样马上响应）
        if (IsConcealed || SystemAsleep) { lastTS = -1; return 2; }
        // 一帧最多算 0.1 秒（15 帧时一帧 0.067 秒，要算全；卡了很久的那一帧不一下子跳太远）
        double dt = lastTS < 0 ? 1.0 / 60 : Math.Min(0.1, now - lastTS);
        lastTS = now;
        for (int i = 0; i < later.Count; i++)
        {
            if (later[i].At > now) continue;
            var d = later[i].Do;
            later.RemoveAt(i--);
            d();
        }
        UpdateFoods(dt);
        PollPlatforms(now);
        UpdateSocial(now);
        if (now - lastFullscreenCheck >= 1) { lastFullscreenCheck = now; CheckFullscreen(); }
        Func<nint, Box?>? frameOf = windowPlay ? id => FrameOfPerch(id) : null;
        // 只有跟班在跑、桌面上的都安静着：桌面上的照旧一秒 30 帧（隔一帧更新一次），不被跟班拉到 60
        var tag = Tagalong is { Shown: true } t ? t : null;      // 藏着的跟班不算、也不更新
        bool halfRate = calmBeforeTag && tag?.IsCalm == false;
        skipParity = halfRate && !skipParity;
        if (skipParity) skippedDT += dt;
        else
        {
            double adt = Math.Min(0.1, dt + skippedDT);
            skippedDT = 0;
            foreach (var a in actors.ToList()) a.Update(adt, now, Platforms, frameOf);
        }
        tag?.Update(dt, now, Ground);
        calmBeforeTag = foods.Count == 0 && actors.All(a => a.IsCalm);
        Calm = calmBeforeTag && tag?.IsCalm != false;
        Still = Calm && actors.All(a => a.IsStill) && tag?.ParticleCount is null or 0;
        return Still ? 15 : Calm ? 30 : 60;
    }

    /// 站着的那个窗口现在的外框（每帧读）：最大化了、挪到屏幕顶上去了，这一帧就算站不住（不会先跟着窗口飞到屏幕顶再掉）
    Box? FrameOfPerch(nint id)
    {
        if (desk.FrameOf(id, TestPlatformWindows) is not { } f) return null;
        double px = Screens.At(Ground, new Vec(f.MidX, f.MaxY)).Scale;
        return PlatformFinder.AreaFor(f, Ground.Select(s => s.Visible).ToList(), 200 * px * petScale, px) != null ? f : null;
    }

    /// 读窗口位置：平时一秒 4 次（站在窗口上的那只每帧另外读自己脚下那个）
    void PollPlatforms(double now)
    {
        // 平时一秒 4 次；都安静地站在地上时一秒 1 次（省电：要读一遍所有窗口的位置）
        double every = Calm && actors.All(a => !a.IsPerched) ? 1 : 0.25;
        if (!windowPlay || now - lastPlatformPoll < every) return;
        lastPlatformPoll = now;
        var main = MainScreen;
        Platforms = PlatformFinder.Find(desk.Windows(TestPlatformWindows), Ground.Select(s => s.Visible).ToList(),
                                        200 * main.Scale * petScale, main.Scale);
    }

    void UpdateFoods(double dt)
    {
        foreach (var f in foods)
        {
            if (f.Held) continue;
            var screen = Screens.At(Ground, f.Pos);
            if (f.OnGround)
            {
                // 地面变了（进出全屏、任务栏挪了）：低了就掉下去，高了就跟着上去
                double floor = screen.Visible.MinY;
                if (f.Pos.Y > floor + 1) f.OnGround = false;
                else if (f.Pos.Y < floor - 0.5) { f.Pos = f.Pos with { Y = floor }; f.Render(); }
                if (f.OnGround) continue;
            }
            f.Px = screen.Scale;
            f.Vy -= 2400 * f.Px * dt;
            f.Pos = f.Pos with { Y = f.Pos.Y + f.Vy * dt };
            double g = screen.Visible.MinY;
            if (f.Pos.Y <= g)
            {
                f.Pos = f.Pos with { Y = g };
                if (f.Vy < -350 * f.Px) f.Vy = -f.Vy * 0.3; else { f.Vy = 0; f.OnGround = true; }
            }
            f.Render();
        }
    }

    // MARK: 几只之间

    readonly Dictionary<Social.Pair, double> lastPairMet = [];
    readonly Dictionary<int, double> lastPetMet = [];
    double lastMeetCheck = double.NegativeInfinity;

    /// 每帧：分食物、找挨着睡的地方；一秒五次看看有没有碰到的
    void UpdateSocial(double now)
    {
        var live = actors.Where(a => !a.IsConcealed && !a.IsFollowing).ToList();
        if (live.Count == 0) return;
        var pets = live.Select(a => a.Social(a.Serial)).ToList();

        var edible = EdibleFoods;
        var wants = pets.Select(p => p.Mode is not (PetMode.Sleeping or PetMode.Dragging or PetMode.Falling or PetMode.Excited)).ToList();
        var targets = Social.AssignFood(pets.Select((p, i) => (p.X, wants[i])).ToList(), edible.Select(f => f.Pos.X).ToList());
        var racing = Social.Racing(targets);
        for (int k = 0; k < live.Count; k++)
        {
            live[k].TargetFood = targets[k] is int t ? edible[t] : null;
            live[k].Racing = racing[k];
            live[k].SleepSpot = live.Count > 1 ? Social.SleepSpot(pets[k], pets) : null;
            live[k].WaitForBuddy = live.Count > 1 && Social.WaitsForBuddy(pets[k], pets);
        }

        if (live.Count < 2 || now - lastMeetCheck < 0.2) return;
        lastMeetCheck = now;
        double px = MainScreen.Scale;
        var byID = live.ToDictionary(a => a.Serial);
        foreach (var (first, second) in Social.Meetings(pets, now, lastPairMet, lastPetMet, px))
        {
            PetActor a = byID[first], b = byID[second];
            if (!a.Meet(b, 0, false)) continue;
            b.Meet(a, 0.7, true);
            lastPairMet[new Social.Pair(first, second)] = now;
            lastPetMet[first] = now;
            lastPetMet[second] = now;
        }
    }

    // MARK: 电脑联动

    /// 最近一次派了谁（自测用）
    public List<(PetActor Pet, Cue Cue)> LastDispatch { get; private set; } = [];

    /// 真的正在进行的联动（电脑热着、开着会……）：这时候不演示，免得演示的收尾把真的状态撤掉
    readonly HashSet<PetLink> activeLinks = [];
    /// 每项联动演示到第几次了：真的状态来了、又演示了一次、关掉了，旧的那次演示的收尾就作废
    readonly Dictionary<PetLink, int> previewGeneration = [];

    /// 设置里的「演示一下」（Mac 审计加的）：不记进今天的小事、不用真的冷却、不进真的免打扰
    public void Preview(PetLink l)
    {
        if (activeLinks.Contains(l) || IsConcealed) return;
        int token = previewGeneration[l] = previewGeneration.GetValueOrDefault(l) + 1;
        foreach (var h in Happening.Demo(l)) Dispatch(h, force: true, previewing: true);
        if (Happening.DemoEnd(l) is var (after, end))
            After(after, () => { if (previewGeneration.GetValueOrDefault(l) == token) Dispatch(end, force: true, previewing: true); });
    }

    /// 一件电脑上的事：按规则派一只或几只去（几只一起的错开一点时间、台词不重样）
    /// - force：自测时不管设置里的开关
    /// - previewing：演示（见 Preview）
    public void Dispatch(Happening h, bool force = false, bool previewing = false)
    {
        LastDispatch = [];
        if (!force && !LinkEnabled(h.Link)) return;
        // 开视频会议时不陪你打字（大家都躲在边上，会议里打字不该把谁叫出来）
        if (h is Happening.TypingStarted && Quiet.Reasons.Contains(QuietReason.Meeting)) return;
        if (!previewing)
        {
            if (h.IsState)
            {
                previewGeneration[h.Link] = previewGeneration.GetValueOrDefault(h.Link) + 1;
                if (h is Happening.Busy or Happening.Overheated or Happening.BatteryLow or Happening.FocusStarted or Happening.TypingStarted or Happening.MeetingStarted)
                    activeLinks.Add(h.Link);
                else activeLinks.Remove(h.Link);
            }
            switch (h)
            {
                case Happening.Downloaded d: Tally(DayTally.Kind.Downloaded, d.Count); break;
                case Happening.Screenshot: Tally(DayTally.Kind.Screenshot, 1); break;
                case Happening.MeetingStarted: Tally(DayTally.Kind.Meeting, 1); break;
                case Happening.TypedLong: Tally(DayTally.Kind.TypedLong, 1); break;
            }
        }
        int previewToken = previewGeneration.GetValueOrDefault(h.Link);
        // 演示用一个新的派活规则（不动真的冷却）
        var routing = previewing ? new Dispatcher() : dispatcher;
        // 结束免打扰的事（开完会、休息时间到）先解除再派，好让它说出来；开始的派完再进入
        bool ends = h is Happening.MeetingEnded or Happening.BreakStarted or Happening.FocusEnded;
        if (ends && !previewing) ApplyQuiet(h);
        try
        {
            // 跟班不派：它专心跟着指针。状态类的（电脑热、没电）悄悄告诉它，不跟班了照样知道
            var live = actors.Where(a => !a.IsConcealed && !a.IsFollowing).ToList();
            if (Follower is { IsConcealed: false } f)
            {
                if (live.Count == 0)
                {
                    // 桌面上没别的了：在跟班旁边冒个气泡
                    var solo = routing.Plan(h, [new Dispatcher.Pet(0, Tagalong?.Feet.X ?? f.Feet.X, true, true)], desk.Cursor?.X ?? f.Feet.X, desk.Now,
                                               Quiet.IsQuiet, reminders, Random.Shared.Next(60));
                    if (solo.Count > 0) f.Notice(h, solo[0].Cue);
                    LastDispatch = solo.Take(1).Select(p => (f, p.Cue)).ToList();
                    return;
                }
                if (h.IsState && h is not Happening.TypingStarted) f.Perform(h, new Cue(Quiet: true));
            }
            if (live.Count == 0)
            {
                // 都藏起来了：状态类的悄悄记下（显示出来时照样热、照样没电），一次性的就算了
                // 「在打字」不记：不然放出来时每只都坐着敲键盘
                if (h.IsState && h is not Happening.TypingStarted) foreach (var a in actors) a.Perform(h, new Cue(Quiet: true));
                return;
            }
            var pets = live.Select((a, i) => new Dispatcher.Pet(i, a.Feet.X, a.CanReact, a.IsAwake)).ToList();
            var plan = routing.Plan(h, pets, desk.Cursor?.X ?? live[0].Feet.X, desk.Now, Quiet.IsQuiet, reminders, Random.Shared.Next(60));
            // 「歇会儿手吧」让正在敲键盘的那只说（不一定是离鼠标最近的）
            if (h is Happening.TypedLong && plan.Count > 0 && live.FindIndex(a => a.Activity == PetBrain.Activity.Typing) is var ti and >= 0)
                plan = [(ti, 0, plan[0].Cue)];
            int gen = linkGeneration.GetValueOrDefault(h.Link);
            foreach (var (id, delay, cue) in plan)
            {
                var a = live[id];
                if (delay <= 0) { a.Perform(h, cue); continue; }
                // 晚到的那几只：这段时间里这项联动被关掉过（哪怕马上又打开了）就不去了
                later.Add((desk.Now + delay, () =>
                {
                    if (linkGeneration.GetValueOrDefault(h.Link) != gen || !(force || LinkEnabled(h.Link)) || !actors.Contains(a)) return;
                    if ((previewing || h.IsState) && previewGeneration.GetValueOrDefault(h.Link) != previewToken) return;
                    a.Perform(h, cue);
                }));
            }
            LastDispatch = plan.Select(p => (live[p.Id], p.Cue)).ToList();
        }
        finally
        {
            if (!ends && !previewing) ApplyQuiet(h);
        }
    }

    /// 某项联动在设置里关掉了：大家把它带来的道具、状态收起来
    public void Forget(PetLink l)
    {
        linkGeneration[l] = linkGeneration.GetValueOrDefault(l) + 1;
        activeLinks.Remove(l);
        previewGeneration[l] = previewGeneration.GetValueOrDefault(l) + 1;
        foreach (var a in actors) a.Forget(l);
        if (l == PetLink.Apps) SetQuiet(QuietReason.Meeting, false);
        if (l == PetLink.Pomodoro) SetQuiet(QuietReason.Focus, false);
    }

    /// 还排着队、晚一点才做的反应有几件（自测：等上一件事都做完再开始下一步）
    public int Pending => later.Count;

    /// 过几秒再做（跟着舞台的帧走；隐藏、睡眠时停着）
    public void After(double seconds, Action a) => later.Add((desk.Now + seconds, a));

    /// 忘掉冷却（自测、演示用）
    public void ResetLinkCooldowns() => dispatcher.Reset();

    void ApplyQuiet(Happening h)
    {
        bool was = Quiet.IsQuiet;
        var reason = Quiet.Reason;
        Quiet.Apply(h);
        if (Quiet.IsQuiet != was || Quiet.Reason != reason) QuietChanged();
    }

    void SetQuiet(QuietReason r, bool on)
    {
        bool was = Quiet.IsQuiet;
        var reason = Quiet.Reason;
        Quiet.Set(r, on);
        if (Quiet.IsQuiet != was || Quiet.Reason != reason) QuietChanged();
    }

    void QuietChanged()
    {
        foreach (var a in actors) a.Quiet = Quiet.IsQuiet;
        SyncTagalong();
        OnQuietChange?.Invoke(Quiet.Reason);
    }

    /// 一秒看一次：最前面的窗口是不是盖满了整块屏幕（全屏看视频、演示、全屏游戏）
    /// 顺便重新读任务栏（挪了位置、改成自动隐藏时可用区域不一定变，屏幕变了的通知就不来）
    void CheckFullscreen()
    {
        fullscreenScreen = TestFullscreen switch
        {
            true => (desk.Screens.FirstOrDefault(s => s.Primary) ?? desk.Screens[0]).Handle,
            false => null,
            null => global::Tufty.Stage.Ground.FullscreenOn(desk.FullscreenScreen(), desk.Screens),
        };
        bool on = fullscreenScreen != null;
        UpdateGround();
        SetQuiet(QuietReason.Fullscreen, on && quietInFullscreen);
        bool changed = FullscreenNow != on;
        FullscreenNow = on;
        if (changed) SyncTagalong();
    }

    /// 自测：马上看一次全屏（不用等一秒一次）
    public void CheckFullscreenNow() => CheckFullscreen();

    public void Dispose()
    {
        Tagalong?.Dispose();
        Tagalong = null;
        foreach (var a in actors) a.Dispose();
        foreach (var f in foods) f.Dispose();
        actors.Clear();
        foods.Clear();
    }
}
