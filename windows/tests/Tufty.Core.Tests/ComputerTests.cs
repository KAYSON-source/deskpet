using static Tufty.Core.Tests.B;

namespace Tufty.Core.Tests;

/// 照着 Mac 版 Tests/PetCoreTests/ComputerTests.swift 翻的：电脑联动
public class ComputerTests
{
    static List<(int Id, double Delay, Cue Cue)> Plan(Dispatcher d, Happening h, Dispatcher.Pet[] pets, double? mouseX, double now,
                                                      bool quiet = false, ReminderFrequency f = ReminderFrequency.Normal, int seed = 0) =>
        d.Plan(h, pets, mouseX, now, quiet, f, seed);

    static Dispatcher.Pet P(int id, double x, bool free = true, bool awake = true) => new(id, x, free, awake);

    // MARK: - 派谁去

    /// 只派一只：离鼠标最近、有空、醒着的那只
    [Fact]
    public void OneGoesNearestToMouse()
    {
        var d = new Dispatcher();
        var p = Plan(d, new Happening.Screenshot(), [P(0, 100), P(1, 800), P(2, 500)], 700, 0);
        Assert.Equal([1], p.Select(x => x.Id));
        Assert.Equal(0, p[0].Delay);
    }

    /// 开始打字只派一只；不打了大家都听
    [Fact]
    public void TypingStartOneStopEveryone()
    {
        var d = new Dispatcher();
        Dispatcher.Pet[] pets = [P(0, 100), P(1, 800)];
        Assert.Equal([0], Plan(d, new Happening.TypingStarted(), pets, 120, 0).Select(x => x.Id));
        Assert.Equal([0, 1], Plan(d, new Happening.TypingStopped(), pets, 790, 1).Select(x => x.Id).Order());
    }

    /// 最近的那只被你拎着 / 睡着：派下一只；全都睡着就叫醒最近的
    [Fact]
    public void OneSkipsBusyAndSleepingPets()
    {
        var d = new Dispatcher();
        var dl = new Happening.Downloaded("a", "/a");
        Assert.Equal([0], Plan(d, dl, [P(0, 100), P(1, 800, free: false), P(2, 500, awake: false)], 790, 0).Select(x => x.Id));
        d.Reset();
        Assert.Equal([1], Plan(d, dl, [P(0, 100, awake: false), P(1, 800, awake: false)], 790, 0).Select(x => x.Id));
    }

    /// 大家一起：一只比一只晚一点，台词编号不同（不重样）
    [Fact]
    public void EveryoneStaggered()
    {
        var d = new Dispatcher();
        var p = Plan(d, new Happening.Busy(), [P(0, 100), P(1, 800), P(2, 500)], 750, 0, seed: 4);
        Assert.Equal([1, 2, 0], p.Select(x => x.Id));
        Assert.Equal([0, Dispatcher.Stagger, 2 * Dispatcher.Stagger], p.Select(x => x.Delay));
        string[] ls = ["a", "b", "c", "d"];
        Assert.Equal(3, p.Select(x => x.Cue.Line(ls)).Distinct().Count());
    }

    /// 冷却：同一类事短时间内不重复；提醒频率「少一点」冷却翻倍、「多一点」减半
    [Fact]
    public void CooldownScalesWithFrequency()
    {
        Dispatcher.Pet[] pets = [P(0, 0)];
        var d = new Dispatcher();
        var shot = new Happening.Screenshot();
        Assert.NotEmpty(Plan(d, shot, pets, null, 0));
        Assert.Empty(Plan(d, shot, pets, null, 19));
        Assert.NotEmpty(Plan(d, shot, pets, null, 21));
        Assert.Empty(Plan(d, shot, pets, null, 50, f: ReminderFrequency.Fewer));
        Assert.NotEmpty(Plan(d, shot, pets, null, 32, f: ReminderFrequency.More));
        // 别的事不受影响
        Assert.NotEmpty(Plan(d, new Happening.Copied(false), pets, null, 33));
    }

    /// 免打扰：一次性的小事不反应；状态类照样送到（不出声）；会议提醒照样出声
    [Fact]
    public void QuietDropsMomentsKeepsStatesAndUrgent()
    {
        var d = new Dispatcher();
        Dispatcher.Pet[] pets = [P(0, 0), P(1, 300)];
        Assert.Empty(Plan(d, new Happening.Screenshot(), pets, null, 0, quiet: true));
        var hot = Plan(d, new Happening.Busy(), pets, null, 0, quiet: true);
        Assert.True(hot.Count == 2 && hot.All(x => x.Cue.Quiet));
        var meet = Plan(d, new Happening.MeetingSoon("周会", "10:00"), pets, null, 0, quiet: true);
        Assert.True(meet.Count == 1 && !meet[0].Cue.Quiet);
        // 状态类不受冷却影响
        Assert.Equal(2, Plan(d, new Happening.Busy(), pets, null, 1).Count);
    }

    /// 没有桌宠 / 一只有空的都没有：不派
    [Fact]
    public void NobodyToSend()
    {
        var d = new Dispatcher();
        Assert.Empty(Plan(d, new Happening.Screenshot(), [], null, 0));
        Assert.Empty(Plan(d, new Happening.Screenshot(), [P(0, 0, free: false)], null, 0));
        // 没派出去就不算冷却：马上再来一次能派
        Assert.NotEmpty(Plan(d, new Happening.Screenshot(), [P(0, 0)], null, 1));
    }

    // MARK: - 免打扰

    [Fact]
    public void QuietStateReasons()
    {
        var q = new QuietState();
        Assert.False(q.IsQuiet);
        q.Apply(new Happening.MeetingStarted("Zoom"));
        q.Set(QuietReason.Fullscreen, true);
        Assert.Equal(QuietReason.Meeting, q.Reason);
        q.Apply(new Happening.MeetingEnded());
        Assert.Equal(QuietReason.Fullscreen, q.Reason);
        q.Set(QuietReason.Fullscreen, false);
        q.Apply(new Happening.FocusStarted());
        Assert.Equal(QuietReason.Focus, q.Reason);
        q.Apply(new Happening.BreakStarted());
        Assert.False(q.IsQuiet);
    }

    /// 全屏：窗口盖满整块屏幕才算；只是拉到最大（任务栏上面）不算
    [Fact]
    public void FullscreenDetection()
    {
        RectD[] screens = [new(0, 0, 1440, 900), new(1440, 0, 1920, 1080)];
        Assert.True(QuietState.IsFullscreen([new(0, 0, 1440, 900)], screens));
        Assert.True(QuietState.IsFullscreen([new(1440, 0, 1920, 1080)], screens));
        Assert.False(QuietState.IsFullscreen([new(0, 0, 1440, 875)], screens));
        Assert.False(QuietState.IsFullscreen([new(100, 100, 800, 600)], screens));
        Assert.False(QuietState.IsFullscreen([], screens));
    }

    // MARK: - 联动项

    [Fact]
    public void EveryHappeningBelongsToALinkAndHasDemo()
    {
        foreach (var l in Enum.GetValues<PetLink>())
        {
            Assert.True(l.Name().Length > 0 && l.Detail().Length > 0);
            Assert.All(Happening.Demo(l), h => Assert.Equal(l, h.Link));
            if (Happening.DemoEnd(l) is { } end) Assert.True(end.End.Link == l && end.End.IsState);
        }
        Assert.True(PetLink.Downloads.Permission() != null && PetLink.Calendar.Permission() != null);
        Assert.True(!PetLink.Downloads.DefaultOn() && !PetLink.Calendar.DefaultOn() && !PetLink.Typing.DefaultOn());
        Assert.True(PetLink.Heat.DefaultOn() && PetLink.Copy.DefaultOn());
    }

    /// 书和键盘要坐下才拿出来；睡着、被拎着时都收起来
    [Fact]
    public void PropVisibility()
    {
        Assert.True(PropKind.Fan.Shown(PetMode.Walking));
        Assert.False(PropKind.Book.Shown(PetMode.Walking));
        Assert.True(PropKind.Book.Shown(PetMode.Sitting) && PropKind.Keyboard.Shown(PetMode.Sitting));
        foreach (var k in Enum.GetValues<PropKind>()) Assert.True(!k.Shown(PetMode.Sleeping) && !k.Shown(PetMode.Dragging));
    }

    // MARK: - 大脑的反应

    /// 电脑热：拿扇子、隔几秒冒汗；凉下来放下扇子说一句
    [Fact]
    public void HotHoldsFanAndSweats()
    {
        var b = Standing();
        b.Perform(new Happening.Busy(), new Cue());
        Assert.True(b.Hot && b.Prop == new Prop.Fan());
        Assert.NotEmpty(Lines(b.Drain()));
        var e = Tick(b, 6);
        Assert.Contains(new PetEffect.Burst("💦", 1, 18, 40), e);
        b.Perform(new Happening.Cooled(), new Cue());
        Assert.True(!b.Hot && b.Prop == null);
        Assert.Contains(Lines(b.Drain()).FirstOrDefault() ?? "", new[] { "凉快了~", "呼 舒服多了", "活过来了!" });
        // 没热过就不说「凉快了」
        b.Perform(new Happening.Cooled(), new Cue());
        Assert.Empty(Lines(b.Drain()));
    }

    /// 没电走得慢；插上电蹦一下
    [Fact]
    public void LowBatterySlowsDown()
    {
        var b = Standing();
        double normal = b.WalkSpeed;
        b.Perform(new Happening.BatteryLow(15), new Cue());
        Assert.True(b.LowPower && b.WalkSpeed < normal * 0.7);
        b.Perform(new Happening.PluggedIn(), new Cue());
        Assert.False(b.LowPower);
        Assert.Contains(new PetEffect.Hop(380), b.Drain());
    }

    /// 专注：坐下看书、一直坐着；休息时间到伸懒腰叫你
    [Fact]
    public void FocusReadsUntilBreak()
    {
        // 在屏幕左半边：去左下角（第二只往里排一点）；在右半边：去右下角
        var left = Standing();
        Tick(left, 0.1, In(feetX: 300));
        left.Perform(new Happening.FocusStarted(), new Cue(1, 0, false));
        var lx = Assert.IsType<WalkGoal.Wander>(left.Goal).X;
        Assert.InRange(lx, 204.5, 205.5);
        var b = Standing();
        Tick(b, 0.1, In(feetX: 1000));
        b.Perform(new Happening.FocusStarted(), new Cue(1, 0, false));
        Assert.True(b.Mode == PetMode.Walking && b.Prop == new Prop.Book());
        var x = Assert.IsType<WalkGoal.Wander>(b.Goal).X;
        Assert.InRange(x, 1234.5, 1235.5);
        b.Handle(new BodyEvent.Arrived());
        Tick(b, 1);
        Assert.True(b.Mode == PetMode.Sitting && b.Prop == new Prop.Book());
        Assert.False(b.Meet("阿呆"));          // 看书时不起来打招呼
        // 专注中（免打扰）：一直坐着看书，饿了也不念叨
        b.Quiet = true;
        b.Hunger = 10;
        var quiet = Tick(b, 600);
        Assert.True(b.Mode == PetMode.Sitting && b.CurrentActivity == PetBrain.Activity.Reading && Lines(quiet).Count == 0);
        b.Quiet = false;
        b.Perform(new Happening.BreakStarted(), new Cue());
        Assert.True(b.Mode == PetMode.Stretching && b.Prop == null);
        Assert.Contains(Lines(b.Drain()).LastOrDefault() ?? "", new[] { "休息一下!", "起来动一动~", "休息时间到!" });
    }

    /// 打字：坐下敲键盘，停了就起来
    [Fact]
    public void TypingSitsWithKeyboard()
    {
        var b = Standing();
        b.Perform(new Happening.TypingStarted(), new Cue());
        Tick(b, 1);
        Assert.True(b.Mode == PetMode.Sitting && b.Prop == new Prop.Keyboard());
        b.Perform(new Happening.TypingStopped(), new Cue());
        Assert.True(b.Prop == null && b.Mode == PetMode.Idle);
    }

    /// 下载好了：小跑到近的屏幕边，叼起文件，回到原来的地方，说「到啦」
    [Fact]
    public void DownloadFetchRunsToEdgeAndBack()
    {
        var b = Standing();
        Tick(b, 0.1, In(feetX: 1000));
        b.Perform(new Happening.Downloaded("a.zip", "/tmp/a.zip"), new Cue());
        Assert.True(b.IsFetching && b.Mode == PetMode.Walking && b.Prop == null && b.WalkSpeed > 90);
        var edge = Assert.IsType<WalkGoal.Wander>(b.Goal).X;
        Assert.InRange(edge, 1440 - 45 - 0.5, 1440 - 45 + 0.5);
        Assert.False(b.Meet("阿呆"));                      // 取快递时不停下来打招呼
        b.Petted();                                       // 半路被摸：开心一下，脚不停
        Assert.True(b.IsFetching && b.Mode == PetMode.Walking);
        b.Handle(new BodyEvent.Arrived());
        Assert.True(b.Prop == new Prop.File("a.zip", "/tmp/a.zip") && b.Mode == PetMode.Walking);
        var back = Assert.IsType<WalkGoal.Wander>(b.Goal).X;
        Assert.InRange(back, 999.5, 1000.5);
        b.Drain();
        b.Handle(new BodyEvent.Arrived());
        Assert.True(!b.IsFetching && b.Mode == PetMode.Happy);
        Assert.Contains(Lines(b.Drain()).LastOrDefault() ?? "", new[] { "你的文件到啦", "下载好了!", "「a.zip」到啦" });
        // 半路被拖走：落地后直接把文件放在身边
        var c = Standing();
        c.Perform(new Happening.Downloaded("b.zip", "/tmp/b.zip"), new Cue());
        c.BeginDrag(); Tick(c, 0.5);
        c.Handle(new BodyEvent.Landed(0, true));
        Tick(c, 0.2);
        Assert.True(!c.IsFetching && c.Prop == new Prop.File("b.zip", "/tmp/b.zip"));
        // 饿着的时候：放下文件说完「到啦」，不会马上念叨饿
        c.Hunger = 10;
        c.Perform(new Happening.Downloaded("d.zip", "/tmp/d.zip"), new Cue());
        c.Handle(new BodyEvent.Arrived()); c.Drain(); c.Handle(new BodyEvent.Arrived());
        var said = Lines(Tick(c, 3));
        Assert.True((said.Count == 1 && said[0].Contains("到啦")) || said.SequenceEqual(["下载好了!"]), string.Join("|", said));
    }

    /// 叼来的文件：点一下在文件夹里显示，收起来；不点一分钟后自己收
    [Fact]
    public void DownloadedFileRevealOnPoke()
    {
        var b = Standing();
        b.Perform(new Happening.Downloaded("a.zip", "/tmp/a.zip"), new Cue());
        b.Handle(new BodyEvent.Arrived()); b.Handle(new BodyEvent.Arrived());          // 取回来了
        Assert.Equal(new Prop.File("a.zip", "/tmp/a.zip"), b.Prop);
        b.Drain();
        b.BeginDrag(); b.Released(new ReleaseOutcome.Poke());
        Assert.Contains(new PetEffect.RevealFile("/tmp/a.zip"), b.Drain());
        Assert.Null(b.Prop);
        b.Handle(new BodyEvent.Landed(0, true));
        b.Perform(new Happening.Downloaded("b.zip", "/tmp/b.zip"), new Cue());
        b.Handle(new BodyEvent.Arrived()); b.Handle(new BodyEvent.Arrived());
        Assert.NotNull(b.Prop);
        Tick(b, PetBrain.FileHoldTime + 1);
        Assert.Null(b.Prop);
    }

    /// 会议提醒：举牌走到屏幕中间；睡着的也叫醒；点一下知道了
    [Fact]
    public void MeetingSignWalksToCenter()
    {
        var b = Standing();
        b.ToggleSleep(); b.Drain();
        b.Perform(new Happening.MeetingSoon("周会", "10:00"), new Cue());
        Assert.Equal(new Prop.Sign("10:00\n周会"), b.Prop);
        Assert.NotEqual(PetMode.Sleeping, b.Mode);
        Assert.False(b.Meet("阿呆"));          // 举着牌子不停下来打招呼
        Tick(b, PetBrain.StretchLength + 0.2, In(feetX: 200));
        b.Handle(new BodyEvent.Arrived());
        // 到了中间就站着举牌：不乱跑、饿了也不念叨
        b.Hunger = 10;
        var held = Tick(b, 30, In(feetX: 720));
        Assert.True(b.Mode == PetMode.Idle && Lines(held).Count == 0);
        b.Handle(new BodyEvent.Landed(0, true));
        b.BeginDrag(); b.Released(new ReleaseOutcome.Poke());
        Assert.Null(b.Prop);
    }

    /// 免打扰：自己不主动说话（饿了不念叨、热了不喊），你摸它照样回你
    [Fact]
    public void QuietSilencesChatterButNotReplies()
    {
        var b = Standing();
        b.Quiet = true;
        b.Hunger = 10;
        Assert.Empty(Lines(Tick(b, 120)));
        b.Perform(new Happening.Busy(), new Cue(Quiet: true));
        Assert.True(Lines(b.Drain()).Count == 0 && b.Hot);
        b.Petted();
        Assert.NotEmpty(Lines(b.Drain()));
    }

    /// 联动关掉了：它带来的状态悄悄收起来
    [Fact]
    public void ForgetClearsLinkState()
    {
        var b = Standing();
        b.Perform(new Happening.Busy(), new Cue()); b.Perform(new Happening.TypingStarted(), new Cue());
        b.Drain();
        b.Forget(PetLink.Heat);
        Assert.False(b.Hot);
        b.Forget(PetLink.Typing);
        Assert.True(b.CurrentActivity == null && b.Prop == null);
        Assert.Empty(Lines(b.Drain()));
    }

    // MARK: - 被会议提醒、开会打断后接着做

    /// 专注看书时来了会议提醒：举牌时不去打字；点一下放下牌子后走回原来的位置接着看书
    [Fact]
    public void ReadingResumesAfterMeetingSign()
    {
        var b = Standing();
        Tick(b, 0.1, In(feetX: 1000));
        b.Perform(new Happening.FocusStarted(), new Cue(1, 0, false));
        b.Handle(new BodyEvent.Arrived());
        Tick(b, 1, In(feetX: 1235));
        Assert.True(b.Mode == PetMode.Sitting && b.CurrentActivity == PetBrain.Activity.Reading);
        b.Perform(new Happening.MeetingSoon("周会", "10:00"), new Cue(Quiet: true));
        Assert.True(b.Prop == new Prop.Sign("10:00\n周会") && b.CurrentActivity == null);
        b.Perform(new Happening.TypingStarted(), new Cue());
        Assert.Null(b.CurrentActivity);                   // 举着牌子不去打字
        b.Handle(new BodyEvent.Arrived());
        Tick(b, 2, In(feetX: 720));
        b.BeginDrag(); b.Released(new ReleaseOutcome.Poke());
        Assert.True(b.Prop == new Prop.Book() && b.CurrentActivity == PetBrain.Activity.Reading);
        b.Handle(new BodyEvent.Landed(0, true));
        Tick(b, 0.5, In(feetX: 720));
        Assert.Equal(PetMode.Walking, b.Mode);
        var x = Assert.IsType<WalkGoal.Wander>(b.Goal).X;
        Assert.InRange(x, 1234.5, 1235.5);
        b.Handle(new BodyEvent.Arrived());
        Tick(b, 1, In(feetX: 1235));
        Assert.True(b.Mode == PetMode.Sitting && b.Prop == new Prop.Book());
    }

    /// 打字时来了会议提醒：牌子自己放下后接着敲键盘；举牌时你已经不打了就不用接着
    [Fact]
    public void TypingResumesAfterSignUnlessStopped()
    {
        var b = Standing();
        b.Perform(new Happening.TypingStarted(), new Cue()); Tick(b, 1);
        b.Perform(new Happening.MeetingSoon("周会", "10:00"), new Cue());
        b.Handle(new BodyEvent.Arrived());
        Tick(b, PetBrain.SignHoldTime + 1, In(feetX: 720));
        Assert.True(b.CurrentActivity == PetBrain.Activity.Typing && b.Prop == new Prop.Keyboard() && b.Mode == PetMode.Sitting);

        var c = Standing();
        c.Perform(new Happening.TypingStarted(), new Cue()); Tick(c, 1);
        c.Perform(new Happening.MeetingSoon("周会", "10:00"), new Cue());
        c.Perform(new Happening.TypingStopped(), new Cue());
        c.Handle(new BodyEvent.Arrived());
        Tick(c, PetBrain.SignHoldTime + 1, In(feetX: 720));
        Assert.True(c.CurrentActivity == null && c.Prop == null);
    }

    /// 开会：看书的先放下躲起来，开完会接着看；躲着的时候打字不出来
    [Fact]
    public void MeetingPausesActivityAndHidesFromTyping()
    {
        var b = Standing();
        Tick(b, 0.1, In(feetX: 1000));
        b.Perform(new Happening.FocusStarted(), new Cue());
        b.Handle(new BodyEvent.Arrived()); Tick(b, 1, In(feetX: 1330));
        b.Quiet = true;
        b.Perform(new Happening.MeetingStarted("腾讯会议"), new Cue(Quiet: true));
        Assert.True(b.CurrentActivity == null && b.IsHidden && b.Prop == null);
        b.Perform(new Happening.MeetingEnded(), new Cue());
        Assert.True(b.CurrentActivity == PetBrain.Activity.Reading && b.Prop == new Prop.Book());

        var c = Standing();
        c.Quiet = true;
        c.Perform(new Happening.MeetingStarted("腾讯会议"), new Cue(Quiet: true));
        c.Perform(new Happening.TypingStarted(), new Cue(Quiet: true));
        Assert.True(c.CurrentActivity == null && c.IsHidden);     // 开会躲着：会议里打字不出来
        c.Quiet = false;
        c.Perform(new Happening.MeetingEnded(), new Cue());
        Assert.Null(c.CurrentActivity);                    // 开会前没在做事：开完会也不凭空打字
    }

    // MARK: - 只有跟班一只时说的那句

    [Fact]
    public void TagalongLines()
    {
        Assert.Equal("「报告.pdf」下载好了", new Happening.Downloaded("报告.pdf", "/tmp/x").TagalongLine);
        Assert.Equal("10:30 要开会：周会", new Happening.MeetingSoon("周会", "10:30").TagalongLine);
        Assert.Equal("电量只剩 10% 了", new Happening.BatteryLow(10).TagalongLine);
        // 打字、复制这些不说（跟班就在指针旁边，太吵）
        Assert.Null(new Happening.TypingStarted().TagalongLine);
        Assert.Null(new Happening.Copied(true).TagalongLine);
        Assert.Null(new Happening.Busy().TagalongLine);
    }
}
