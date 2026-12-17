using Tufty.Core;

namespace Tufty.Stage.Tests;

/// 照着 Mac 版 Tests/PetStageTests/StageTests.swift 翻的，外加几只之间（打招呼、抢食物、一起睡）。
/// 都在假桌面上跑（FakeDesktop）：不开真窗口，时间由测试推着走
public class StageTests
{
    static (Stage Stage, FakeDesktop Desk, EventBus Bus) Make(params ScreenInfo[] screens)
    {
        var desk = new FakeDesktop(screens);
        var bus = new EventBus();
        return (new Stage(bus, desk), desk, bus);
    }

    static FakeWindow Win(FakeDesktop d, PetActor a) => d.Created.First(w => w.Handle == a.WindowHandle);

    /// 隐藏：所有窗口都拿走，隐藏期间新上场的也藏着；显示：全部回来
    [Fact]
    public void ConcealHidesAllPetsAndRevealBringsThemBack()
    {
        var (stage, desk, _) = Make();
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie);
        Assert.True(a.WindowVisible);
        stage.SetConcealed(true);
        Assert.True(stage.IsConcealed && a.IsConcealed && !a.WindowVisible);
        var b = stage.Add(null, "二号", null, PetStyle.Paper);
        Assert.True(b.IsConcealed && !b.WindowVisible);
        stage.SetConcealed(false);
        Assert.True(!stage.IsConcealed && a.WindowVisible && b.WindowVisible);
    }

    /// 隐藏期间不按在桌面上的速度饿，而是按离线补算（每小时 25）
    [Fact]
    public void ConcealedTimeCountsAsOffline()
    {
        var (stage, desk, _) = Make();
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie);
        a.Stats = new PetStats { Hunger = 80 };
        stage.SetConcealed(true);
        desk.Clock = desk.Clock.AddHours(2);                  // 藏了 2 小时
        stage.SetConcealed(false);
        Assert.Equal(30, a.Stats.Hunger, 1);
    }

    /// 隐藏时不掉食物（没人能看见、也没人去吃）
    [Fact]
    public void NoFoodWhileConcealed()
    {
        var (stage, _, _) = Make();
        stage.Add(null, "一号", null, PetStyle.Hoodie);
        stage.SetConcealed(true);
        stage.SpawnFood();
        Assert.Equal(0, stage.FoodCount);
    }

    /// 电脑睡着（合盖）那段时间按离线算：每小时饿 25，最多饿到 20；醒来后接着正常饿
    [Fact]
    public void SystemSleepCountsAsOffline()
    {
        var (stage, desk, _) = Make();
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie);
        a.Stats = new PetStats { Hunger = 80 };
        stage.WillSleep();
        Assert.True(stage.SystemAsleep);
        desk.Clock = desk.Clock.AddHours(8);                  // 睡了一整晚
        stage.DidWake();
        Assert.False(stage.SystemAsleep);
        Assert.Equal(20, a.Stats.Hunger, 1);                  // 饿到下限为止，没饿坏
    }

    /// 隐藏着的时候电脑睡了又醒：不重复补算（隐藏本身已经按离线算了）
    [Fact]
    public void SleepWhileConcealedDoesNotDoubleCount()
    {
        var (stage, desk, _) = Make();
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie);
        a.Stats = new PetStats { Hunger = 80 };
        stage.SetConcealed(true);
        var hiddenAt = a.Stats.UpdatedAt;
        desk.Clock = desk.Clock.AddHours(1);                  // 藏了 1 小时
        stage.WillSleep(); stage.DidWake();
        Assert.Equal(hiddenAt, a.Stats.UpdatedAt);            // 睡眠没有动它的时间
        stage.SetConcealed(false);
        Assert.Equal(55, a.Stats.Hunger, 1);
    }

    /// 藏着的时候你离开又回来了：显示出来后它们知道你在（不会一直睡）
    [Fact]
    public void PresenceChangesWhileConcealedAreDeliveredOnReveal()
    {
        var (stage, _, bus) = Make();
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie);
        bus.Publish(new PetEvent.UserAway());
        Assert.True(a.UserAway);
        stage.SetConcealed(true);
        bus.Publish(new PetEvent.UserBack());
        Assert.True(a.UserAway);                              // 藏着：先不打扰
        stage.SetConcealed(false);
        Assert.False(a.UserAway);

        stage.SetConcealed(true);                             // 反过来：藏着时你走了
        bus.Publish(new PetEvent.UserAway());
        bus.Publish(new PetEvent.LateNight());                // 过时的催睡不补
        stage.SetConcealed(false);
        Assert.True(a.UserAway);
    }

    /// 拔掉显示器：窗口所在的屏幕没了 → 算看不见；躲边只露一半 → 还算看得见
    [Fact]
    public void WindowVisibilityAcrossScreens()
    {
        var main = new Box(0, 0, 1440, 875);
        var side = new Box(1440, 0, 1440 + 1920, 1055);
        var onSide = Box.FromXYWH(2000, 100, 320, 300);
        Assert.True(Stage.IsVisible(onSide, [main, side]));
        Assert.False(Stage.IsVisible(onSide, [main]));         // 右边那块被拔了
        Assert.True(Stage.IsVisible(Box.FromXYWH(-160, 100, 320, 300), [main]));
        Assert.False(Stage.IsVisible(Box.FromXYWH(-310, 100, 320, 300), [main]));   // 只剩 10 点宽：等于看不见
    }

    [Theory]
    [InlineData(96)]
    [InlineData(120)]
    [InlineData(144)]
    [InlineData(192)]
    public void UnplugDoesNotCountTransparentWindowMarginAsAPet(int dpi)
    {
        var main = new ScreenInfo(1, "main", new(0,-1440,2560,0), new(0,-1392,2560,0), 96, true, 60);
        var left = new ScreenInfo(2, "left", new(-1080,-1860,0,60), new(-1080,-1812,0,60), dpi, false, 60);
        var (stage, desk, _) = Make(main, left);
        var a = stage.Add(null, "A", null, PetStyle.Hoodie);
        a.Recall(new Vec(-95 * left.Scale, -700));
        desk.Run(stage, 0.05);
        Assert.True(a.BodyFrame.MaxX < 0, $"{a.BodyFrame}");
        Assert.True(Stage.IsVisible(a.WindowFrame, [main.Visible]), $"{a.WindowFrame}");
        desk.ScreenList.Remove(left);
        stage.ScreensChanged();
        Assert.True(main.Visible.Contains(a.Feet), $"feet={a.Feet} body={a.BodyFrame} window={a.WindowFrame}");
        desk.ScreenList.Add(left);
        stage.ScreensChanged();
        Assert.True(main.Visible.Contains(a.Feet));
    }

    [Fact]
    public void HiddenSleepAndUnplugRemainHiddenUntilReveal()
    {
        var main = new ScreenInfo(1, "main", new(0,-1440,2560,0), new(0,-1392,2560,0), 96, true, 60);
        var left = new ScreenInfo(2, "left", new(-1080,-1860,0,60), new(-1080,-1812,0,60), 144, false, 60);
        var (stage, desk, _) = Make(main, left);
        var a = stage.Add(null, "A", null, PetStyle.Hoodie);
        a.Recall(new Vec(-600, -700));
        desk.Run(stage, 0.1);
        a.Stats = new PetStats { Hunger = 80 };
        stage.SetConcealed(true);
        stage.WillSleep();
        stage.WillSleep();
        desk.Clock = desk.Clock.AddHours(1);
        desk.ScreenList.Remove(left);
        stage.DidWake();
        stage.DidWake();
        stage.ScreensChanged();
        Assert.True(stage.IsConcealed && !stage.SystemAsleep && !a.WindowVisible);
        stage.SetConcealed(false);
        Assert.Equal(55, a.Stats.Hunger, 1);
        Assert.True(main.Visible.Contains(a.Feet));
    }

    /// 屏幕布局变了、桌宠已经看不见：叫回主屏幕
    [Fact]
    public void LostPetIsRecalledWhenScreensChange()
    {
        var side = new ScreenInfo(2, "SIDE", new Box(1440, 0, 3360, 1080), new Box(1440, 0, 3360, 1080), 96, false, 60);
        var (stage, desk, _) = Make(new ScreenInfo(1, "MAIN", new Box(0, 0, 1440, 900), new Box(0, 25, 1440, 900), 96, true, 60), side);
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie);
        a.Recall(new Vec(2400, 500));                          // 在右边那块屏幕上
        desk.Run(stage, 0.1);
        desk.ScreenList.RemoveAt(1);                          // 拔掉
        stage.ScreensChanged();
        desk.Run(stage, 1.0 / 60);
        Assert.True(Math.Abs(a.WindowFrame.MidX - 720) < 5, $"{a.WindowFrame}");
    }

    /// 设置页改大小：所有桌宠马上变，脚底不动；之后上场的也是这个大小。窗口只放大、不缩小
    [Fact]
    public void PetScaleAppliesToEveryPetAndKeepsFeetInPlace()
    {
        var (stage, desk, _) = Make();
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie);
        var f0 = a.WindowFrame;
        Assert.True(a.Scale == 1 && f0.Width == 320 && f0.Height == 330, $"{f0}");

        stage.PetScale = 1.5;
        var f1 = a.WindowFrame;
        Assert.Equal(1.5, a.Scale);
        Assert.True(f1.Width == 480 && f1.Height == 495, $"{f1}");
        Assert.True(Math.Abs(f1.MidX - f0.MidX) < 1 && Math.Abs(f1.MinY - f0.MinY) < 1, $"{f0} → {f1}");   // 脚底中心没动

        stage.PetScale = 0.7;
        Assert.True(a.Scale == 0.7 && a.WindowFrame.Width == 320);   // 小一点时窗口还是标准大小（气泡要地方放）
        var b = stage.Add(null, "二号", null, PetStyle.Paper);
        Assert.Equal(0.7, b.Scale);

        stage.PetScale = 9;                                          // 超出范围：夹住
        Assert.True(a.Scale == 1.5 && b.Scale == 1.5);
    }

    [Fact]
    public void ReminderFrequencyReachesEveryPet()
    {
        var (stage, _, _) = Make();
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie);
        Assert.Equal(ReminderFrequency.Normal, a.Reminders);
        stage.Reminders = ReminderFrequency.More;
        Assert.Equal(ReminderFrequency.More, a.Reminders);
        var b = stage.Add(null, "二号", null, PetStyle.Hoodie);
        Assert.Equal(ReminderFrequency.More, b.Reminders);
    }

    // MARK: 舞台：多只桌宠怎么排开（Mac 的 PetBodyTests 里的两个）

    [Fact]
    public void SpreadCentersPetsWithGaps()
    {
        var screen = new Box(0, 0, 1440, 875);
        Assert.Equal([720], Stage.Spread(1, screen));
        Assert.Equal([540, 720, 900], Stage.Spread(3, screen));
        Assert.Empty(Stage.Spread(0, screen));
    }

    [Fact]
    public void SpreadSqueezesOnSmallScreen()
    {
        var small = Box.FromXYWH(100, 0, 600, 400);
        var xs = Stage.Spread(6, small);
        Assert.Equal(6, xs.Count);
        Assert.True(xs[0] >= small.MinX + 100 && xs[^1] <= small.MaxX - 100);
    }

    // MARK: Windows 多的：整个舞台在假桌面上跑

    static double Floor(FakeDesktop d) => d.ScreenList[0].Visible.MinY;
    static bool OnFloor(FakeDesktop d, PetActor a) => Math.Abs(a.Feet.Y - Floor(d)) < 1;

    /// 刚上场从半空掉下来，落在任务栏上面（可用区域的底）
    [Fact]
    public void PetsLandOnTheFloor()
    {
        var (stage, desk, _) = Make();
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie);
        desk.Run(stage, 4, () => OnFloor(desk, a) && a.Mode != PetMode.Falling);
        Assert.True(OnFloor(desk, a), $"{a.Feet}");
        // 窗口跟着脚底：脚在窗口底上面 44 点，水平居中
        Assert.Equal(a.Feet.Y - 44, a.WindowFrame.MinY, 0);
        Assert.Equal(a.Feet.X, a.WindowFrame.MidX, 0);
    }

    /// 两只碰到打招呼，抢一份食物，你离开了挨着睡（Mac 自测 --self-test-actions 的「多只互动」）
    [Fact]
    public void TwoPetsMeetRaceForFoodAndSnuggle()
    {
        var (stage, desk, bus) = Make();
        stage.AutoHide = false;
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie);
        var b = stage.Add(null, "二号", null, PetStyle.Hoodie);
        void Settle() => desk.Run(stage, 5, () => OnFloor(desk, a) && OnFloor(desk, b) && a.Mode != PetMode.Falling && b.Mode != PetMode.Falling);
        void Calm() { foreach (var p in new[] { a, b }) { p.Handle(new PetEvent.UserBack()); p.NoteInteraction(); p.Force(PetMode.Idle, 60); } }
        double mid = 720, floorY = Floor(desk);

        // 1. 碰到打招呼：b 走到 a 身边
        a.Recall(new Vec(mid - 150, floorY + 200));
        b.Recall(new Vec(mid + 150, floorY + 200));
        Settle(); Calm();
        stage.ForgetMeetings();
        b.Force(PetMode.Walking, 60, a.Feet.X + 30);
        desk.Run(stage, 12, () => a.Mode == PetMode.Happy || b.Mode == PetMode.Happy);
        Assert.True(a.Mode == PetMode.Happy || b.Mode == PetMode.Happy, $"a={a.Mode} b={b.Mode}");
        desk.Run(stage, 3, () => a.Mode == PetMode.Happy && b.Mode == PetMode.Happy);
        Assert.True(a.Mode == PetMode.Happy && b.Mode == PetMode.Happy, $"a={a.Mode} b={b.Mode}");
        Assert.Contains(b.LastSaid, b.Personality.GreetLines(a.Name).Select(l => PersonaFlavor.Apply(l, b.Persona, new PetRandom(0))));
        Assert.Contains(a.LastSaid, a.Personality.ReplyLines());
        Assert.True((b.Feet.X - a.Feet.X) * a.Facing > 0 && (a.Feet.X - b.Feet.X) * b.Facing > 0, "面对面");

        // 2. 抢一份食物：两只离得一样远
        a.Recall(new Vec(mid - 260, floorY + 200));
        b.Recall(new Vec(mid + 260, floorY + 200));
        Settle(); Calm();
        stage.SpawnFood(new Vec(mid, floorY + 120));
        desk.Run(stage, 4, () => a.Mode == PetMode.Walking && b.Mode == PetMode.Walking);
        Assert.True(a.Mode == PetMode.Walking && b.Mode == PetMode.Walking, $"两只都冲过去 a={a.Mode} b={b.Mode}");
        desk.Run(stage, 10, () => stage.FoodCount == 0);
        Assert.Equal(0, stage.FoodCount);
        desk.Run(stage, 0.15);
        var (win, lose) = a.Mode == PetMode.Eating ? (a, b) : (b, a);
        Assert.Contains(win.LastSaid, win.Personality.WinLines(lose.Name));
        double gapBefore = Math.Abs(win.Feet.X - lose.Feet.X);
        desk.Run(stage, 3, () => lose.Personality.LostFoodLines(win.Name).Contains(lose.LastSaid));
        Assert.Contains(lose.LastSaid, lose.Personality.LostFoodLines(win.Name));
        Assert.True(Math.Abs(win.Feet.X - lose.Feet.X) > gapBefore + 40, "没抢到的退开一步");

        // 3. 一起睡：a 睡着，你「离开了」，b 走过去挨着它睡
        a.Recall(new Vec(mid - 250, floorY + 200));
        b.Recall(new Vec(mid + 150, floorY + 200));
        Settle(); Calm();
        a.Force(PetMode.Sleeping, 60);
        b.Handle(new PetEvent.UserAway());
        desk.Run(stage, 15, () => b.IsSnuggling);
        Assert.True(b.IsSnuggling && b.Mode == PetMode.Sleeping, $"b={b.Mode}");
        Assert.True(Math.Abs(a.Feet.X - b.Feet.X) < a.WindowFrame.Width * 0.45, "挨得很近");
        foreach (var p in new[] { a, b }) p.Handle(new PetEvent.UserBack());
        desk.Run(stage, 3, () => a.Mode != PetMode.Sleeping && b.Mode != PetMode.Sleeping);
        Assert.True(a.Mode != PetMode.Sleeping && b.Mode != PetMode.Sleeping, "你回来了一起醒");
    }

    /// 拖着它甩向屏幕边：贴在边上只露一点；鼠标靠近探出来
    [Fact]
    public void FlingToTheEdgeDocks()
    {
        var (stage, desk, _) = Make();
        stage.AutoHide = false;
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie);
        desk.Run(stage, 4, () => OnFloor(desk, a) && a.Mode != PetMode.Falling);
        var w = Win(desk, a);
        var start = new Vec(a.Feet.X, a.Feet.Y + 40);
        w.Events.MouseDown(start);
        for (int i = 1; i <= 6; i++)
        {
            desk.Now += 1.0 / 60;
            w.Events.MouseMoved(new Vec(start.X + 40 * i, start.Y + 30));
        }
        w.Events.MouseUp(new Vec(start.X + 240, start.Y + 30));
        desk.Run(stage, 3, () => a.Mode == PetMode.Docked);
        Assert.Equal(PetMode.Docked, a.Mode);
        desk.Run(stage, 2);
        Assert.InRange(1440 - a.BodyFrame.MinX, 25, 35);       // 只露 30 点
    }

    /// 摸头：鼠标在头上来回蹭几下（没按键）→ 开心，今天的「摸头」记一次
    [Fact]
    public void RubbingTheHeadCountsAsPetting()
    {
        var (stage, desk, _) = Make();
        stage.AutoHide = false;
        var tally = new List<DayTally.Kind>();
        stage.OnTally = (k, _) => tally.Add(k);
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie);
        desk.Run(stage, 4, () => OnFloor(desk, a) && a.Mode != PetMode.Falling);
        a.Force(PetMode.Idle, 60);
        var head = a.BodyFrame;
        double y = head.MaxY - 30;
        for (int i = 0; i < 240 && !tally.Contains(DayTally.Kind.Petted); i++)
        {
            desk.Cursor = new Vec(head.MidX + Math.Sin(i * 0.5) * 25, y);
            desk.Run(stage, 1.0 / 60);
        }
        Assert.Contains(DayTally.Kind.Petted, tally);
    }

    /// 15 帧时时间照样按真的走（大脑里的时钟不会变慢）
    [Fact]
    public void TimeRunsAtRealSpeedAtFifteenFrames()
    {
        var (stage, desk, _) = Make();
        stage.AutoHide = false;
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie);
        desk.Run(stage, 4, () => OnFloor(desk, a) && a.Mode != PetMode.Falling);
        a.Force(PetMode.Idle, 600);
        desk.Run(stage, 2);
        Assert.Equal(15, stage.Step(desk.Now += 1.0 / 15));
        var before = a.Stats.Hunger;
        double t0 = desk.Now;
        for (int i = 0; i < 15 * 60; i++) Assert.Equal(15, stage.Step(desk.Now += 1.0 / 15));     // 一分钟，每秒 15 帧
        var after60 = a.Stats.Hunger;
        // 同样一分钟、每秒 60 帧
        var (stage2, desk2, _) = Make();
        stage2.AutoHide = false;
        var b = stage2.Add(null, "二号", null, PetStyle.Hoodie);
        desk2.Run(stage2, 4, () => OnFloor(desk2, b) && b.Mode != PetMode.Falling);
        b.Force(PetMode.Idle, 600);
        desk2.Run(stage2, 2);
        var b0 = b.Stats.Hunger;
        desk2.Run(stage2, 60);
        Assert.Equal(b0 - b.Stats.Hunger, before - after60, 3);
        Assert.True(before - after60 > 0, "一分钟里饿了一点");
    }

    /// 帧率：有东西在动 60；全部安静 30（和 Mac 一样）；连 emoji、气泡也没在动 15；全部隐藏一秒 2 次
    [Fact]
    public void FrameRateFollowsHowMuchIsMoving()
    {
        var (stage, desk, _) = Make();
        stage.AutoHide = false;
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie);
        Assert.Equal(60, stage.Step(desk.Now += 1.0 / 60));     // 正往下掉
        desk.Run(stage, 4, () => OnFloor(desk, a) && a.Mode != PetMode.Falling);
        a.Force(PetMode.Idle, 60);
        desk.Run(stage, 2);
        Assert.Equal(15, stage.Step(desk.Now += 1.0 / 60));     // 站着只剩呼吸
        a.Say("你好");
        Assert.Equal(30, stage.Step(desk.Now += 1.0 / 60));     // 气泡淡入
        desk.Run(stage, 0.5);
        Assert.Equal(15, stage.Step(desk.Now += 1.0 / 60));     // 气泡停稳了
        desk.Cursor = a.Feet;                                  // 鼠标靠近：马上回到 60
        Assert.Equal(60, stage.Step(desk.Now += 1.0 / 60));
        desk.Cursor = new Vec(-10_000, -10_000);
        a.Force(PetMode.Sleeping, 60);                         // 睡觉冒 💤：和 Mac 一样还算安静（30），💤 飘完了 15
        var seen = new HashSet<double>();
        for (int i = 0; i < 600; i++) seen.Add(stage.Step(desk.Now += 1.0 / 60));
        Assert.Subset(new HashSet<double> { 15, 30 }, seen.Where(f => f != 60).ToHashSet());
        Assert.Contains(30.0, seen);
        stage.SetConcealed(true);                              // 全部隐藏：一秒只醒两次
        Assert.Equal(2, stage.Step(desk.Now += 1.0 / 60));
    }
}
