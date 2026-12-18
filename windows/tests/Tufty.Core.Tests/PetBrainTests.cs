using static Tufty.Core.Tests.B;

namespace Tufty.Core.Tests;

/// 照着 Mac 版 Tests/PetCoreTests/PetBrainTests.swift 一个一个翻的（加上 StatsTests 里和大脑有关的三个）
public class PetBrainTests
{
    [Fact]
    public void FreeChoicesBreakRunsAndExpire()
    {
        var h = new FreeChoices();
        Assert.Equal(PetMode.Walking, h.Accept(PetMode.Walking, 0));
        Assert.Equal(PetMode.Walking, h.Accept(PetMode.Walking, 4));
        Assert.Equal(PetMode.Idle, h.Accept(PetMode.Walking, 8));
        Assert.Equal(PetMode.Idle, h.Accept(PetMode.Idle, 10));
        Assert.Equal(PetMode.Sitting, h.Accept(PetMode.Idle, 12));
        Assert.Equal(PetMode.Idle, h.Accept(PetMode.Sitting, 17));
        Assert.Equal(PetMode.Lying, h.Accept(PetMode.Lying, 20));
        Assert.Equal(PetMode.Lying, h.Accept(PetMode.Lying, 38));
        Assert.Equal(PetMode.Idle, h.Accept(PetMode.Lying, 55.99));
    }

    [Fact]
    public void FreeCooldownSurvivesOtherChoices()
    {
        var h = new FreeChoices();
        Assert.Equal(PetMode.Rolling, h.Accept(PetMode.Rolling, 0));
        Assert.Equal(PetMode.Stretching, h.Accept(PetMode.Stretching, 4));
        Assert.Equal(PetMode.Walking, h.Accept(PetMode.Rolling, 23.99));
        Assert.Equal(PetMode.Rolling, h.Accept(PetMode.Rolling, 24));
        Assert.Equal(PetMode.Idle, h.Accept(PetMode.Stretching, 27.99));
        Assert.Equal(PetMode.Stretching, h.Accept(PetMode.Stretching, 28));
    }

    [Fact]
    public void CooldownFallbackStillChecksRunsAndIsLocal()
    {
        var h = new FreeChoices();
        h.Accept(PetMode.Rolling, 0);
        h.Accept(PetMode.Walking, 1);
        h.Accept(PetMode.Walking, 2);
        Assert.Equal(PetMode.Idle, h.Accept(PetMode.Rolling, 3));
        Assert.Equal(PetMode.Rolling, new FreeChoices().Accept(PetMode.Rolling, 3));
        h.Accept(PetMode.Stretching, 4);
        h.Accept(PetMode.Idle, 5);
        h.Accept(PetMode.Idle, 6);
        Assert.Equal(PetMode.Sitting, h.Accept(PetMode.Stretching, 7));
    }

    [Fact]
    public void ManualSleepListeningAndRecallBypassFreeChoices()
    {
        var b = Make();
        b.Force(PetMode.Idle);
        b.ToggleSleep();
        Assert.Equal(PetMode.Sleeping, b.Mode);
        b.StartListening();
        Assert.Equal(PetMode.Stretching, b.Mode);
        b.StopListening();
        b.Recall();
        Assert.Equal(PetMode.Falling, b.Mode);
    }

    /// 让它走到侧边躲好
    static PetBrain DockedBrain()
    {
        var b = Make();
        b.Start();
        Run(b, 1);
        b.ToggleHide();
        b.Handle(new BodyEvent.Docked());
        b.Drain();
        Assert.Equal(PetMode.Docked, b.Mode);
        return b;
    }

    static bool IsNag(string s) => PetBrain.NagLines.Contains(s);

    // MARK: - 自动躲边

    [Fact]
    public void GoesToHideAfter25SecondsWithoutInteraction()
    {
        var b = Make();
        b.Start();
        var effects = Run(b, 60, until: x => x.IsHidden);
        Assert.True(b.IsHidden);
        Assert.True(b.Mode == PetMode.Walking && b.Goal is WalkGoal.Dock);
        Assert.InRange(b.T, PetBrain.AutoHideDelay, PetBrain.AutoHideDelay + 0.1);
        Assert.Contains(new PetEffect.ChooseDockSide(), effects);
    }

    [Fact]
    public void InteractionResetsHideTimer()
    {
        var b = Make();
        b.Start();
        Run(b, 20);
        b.Interacted();
        Run(b, 60, until: x => x.IsHidden);
        Assert.InRange(b.T, 45, 45.1);
    }

    [Fact]
    public void MouseRestingOnPetCountsAsInteraction()
    {
        var b = Make();
        b.Start();
        Run(b, 60, In(mouseOver: true));
        Assert.False(b.IsHidden);
    }

    [Fact]
    public void NeverHidesWhenAutoHideOff()
    {
        var b = Make();
        b.AutoHide = false;
        b.Start();
        Run(b, 120);
        Assert.False(b.IsHidden);
    }

    [Fact]
    public void InteractingWhileDockedComesOut()
    {
        var b = DockedBrain();
        b.Interacted();
        Assert.Contains(new PetEffect.Undock(), b.Drain());
        Assert.True(b.Mode == PetMode.Idle && !b.IsHidden);
    }

    [Fact]
    public void InteractingOnTheWayToHideCancelsIt()
    {
        var b = Make();
        b.Start();
        Run(b, 1);
        b.ToggleHide();
        Assert.True(b.IsHidden);
        b.Interacted();
        Assert.True(!b.IsHidden && b.Mode == PetMode.Idle);
    }

    [Fact]
    public void FoodLuresItOutOfHiding()
    {
        var b = DockedBrain();
        b.Tick(In(food: true));
        Assert.Contains(new PetEffect.Undock(), b.Drain());
        Assert.True(b.Mode == PetMode.Walking && b.Goal is WalkGoal.Food);
        Assert.Equal(95, b.WalkSpeed);
    }

    [Fact]
    public void PeeksOutWhenMouseComesNear()
    {
        var b = DockedBrain();
        b.Tick(In());
        Assert.False(b.WantsReveal);
        b.Tick(In(mouseNear: true));
        Assert.True(b.WantsReveal);
        Assert.Equal(PetMode.Docked, b.Mode);   // 只是探头，不会出来
    }

    // MARK: - 拖拽 / 甩 / 戳

    [Fact]
    public void PokingDockedPetSlidesItOut()
    {
        var b = DockedBrain();
        b.BeginDrag();
        Assert.Equal(PetMode.Dragging, b.Mode);
        b.Released(new ReleaseOutcome.Poke());
        Assert.Contains(new PetEffect.Undock(), b.Drain());
        Assert.True(b.Mode == PetMode.Idle && !b.IsHidden);
    }

    [Fact]
    public void PokingAwakePetMakesItHop()
    {
        var b = Make();
        b.Start(); Run(b, 1);
        b.BeginDrag();
        b.Released(new ReleaseOutcome.Poke());
        var e = b.Drain();
        Assert.Contains(new PetEffect.Hop(420), e);
        Assert.Equal(PetMode.Falling, b.Mode);
        Assert.All(Lines(e), s => Assert.Contains(s, PetBrain.PokeLinesDefault));
    }

    [Fact]
    public void FlingThenSnapEndsDocked()
    {
        var b = Make();
        b.Start(); Run(b, 1);
        b.BeginDrag();
        b.Released(new ReleaseOutcome.Flung());
        Assert.True(b.Mode == PetMode.Falling && !b.IsHidden);
        b.Handle(new BodyEvent.Docked());
        Assert.True(b.Mode == PetMode.Docked && b.IsHidden);
    }

    [Fact]
    public void ReleasingAtEdgeDocksImmediately()
    {
        var b = Make();
        b.Start(); Run(b, 1);
        b.BeginDrag();
        b.Released(new ReleaseOutcome.DockedAtEdge());
        Assert.Equal(PetMode.Docked, b.Mode);
    }

    [Fact]
    public void HardLandingSaysOuch()
    {
        var b = Make();
        b.Start(); Run(b, 1);
        b.BeginDrag();
        b.Released(new ReleaseOutcome.Thrown(2000));
        b.Drain();
        b.Handle(new BodyEvent.Landed(2000, false));
        Assert.Equal(PetMode.Falling, b.Mode);   // 还在弹
        Assert.Single(Lines(b.Drain()));
        b.Handle(new BodyEvent.Landed(300, true));
        Assert.Equal(PetMode.Idle, b.Mode);
        Assert.Empty(Lines(b.Drain()));
    }

    [Fact]
    public void SleepRequestedMidAirHappensAfterLanding()
    {
        var b = Make();
        b.Start();                       // 刚出来，还在往下掉
        Assert.Equal(PetMode.Falling, b.Mode);
        b.ToggleSleep();
        Assert.Equal(PetMode.Falling, b.Mode);     // 不会在半空睡着
        b.Handle(new BodyEvent.Landed(2000, false));
        Assert.Equal(PetMode.Falling, b.Mode);     // 还在弹
        b.Handle(new BodyEvent.Landed(200, true));
        Assert.True(b.Mode == PetMode.Sleeping && b.ManualSleep);   // 落稳就睡
    }

    [Fact]
    public void SleepRequestMidAirCanBeCancelled()
    {
        var b = Make();
        b.Start();
        b.ToggleSleep();
        b.ToggleSleep();                 // 又按了一次：算了
        b.Handle(new BodyEvent.Landed(200, true));
        Assert.Equal(PetMode.Idle, b.Mode);
    }

    [Fact]
    public void CannotStartHidingMidAir()
    {
        var b = Make();
        b.Start();
        b.ToggleHide();
        Assert.True(b.Mode == PetMode.Falling && !b.IsHidden);
    }

    // MARK: - 睡觉

    [Fact]
    public void FallsAsleepWhenUserAwayAndWakesWhenBack()
    {
        var b = Make();
        b.AutoHide = false;
        b.Start();
        Run(b, 5);
        Assert.NotEqual(PetMode.Sleeping, b.Mode);
        b.React(new PetEvent.UserAway());
        Run(b, 10, until: x => x.Mode == PetMode.Sleeping);
        Assert.True(b.Mode == PetMode.Sleeping && !b.ManualSleep);
        Run(b, 5);
        Assert.Equal(PetMode.Sleeping, b.Mode);
        b.Drain();
        b.React(new PetEvent.UserBack());
        Assert.Equal(PetMode.Stretching, b.Mode);      // 睡醒先伸个懒腰
        Assert.Equal(["你回来啦!"], Lines(b.Drain()));
    }

    [Fact]
    public void ManualSleepIgnoresUserActivityAndPetting()
    {
        var b = Make();
        b.Start(); Run(b, 1);
        b.ToggleSleep();
        Assert.True(b.Mode == PetMode.Sleeping && b.ManualSleep);
        b.React(new PetEvent.UserBack());
        Run(b, 10);
        Assert.Equal(PetMode.Sleeping, b.Mode);
        b.Drain();
        b.Petted();
        Assert.Equal(["唔…再睡五分钟"], Lines(b.Drain()));
        Assert.Equal(PetMode.Sleeping, b.Mode);
        b.ToggleSleep();
        Assert.Equal(PetMode.Stretching, b.Mode);
    }

    [Fact]
    public void FoodWakesItUp()
    {
        var b = Make();
        b.Start(); Run(b, 1);
        b.ToggleSleep();
        b.FoodSpawned();
        Assert.Equal(PetMode.Stretching, b.Mode);
        b.Tick(In(food: true));
        Assert.True(b.Mode == PetMode.Walking && b.Goal is WalkGoal.Food);    // 伸懒腰也挡不住吃的
        Assert.Equal("闻到香味了!", Lines(b.Drain()).Last());
    }

    // MARK: - 饱食度 / 吃东西

    [Fact]
    public void HungerDropsAboutOnePointEvery36Seconds()
    {
        var b = Make();
        b.AutoHide = false;
        b.Start();
        Run(b, 360);
        Assert.InRange(b.Hunger, 69.9, 70.1);
    }

    [Fact]
    public void EatingFillsUpToHundred()
    {
        var b = Make();
        b.Hunger = 80;
        b.Ate(handFed: false);
        Assert.Equal(100, b.Hunger);
        Assert.Equal(PetMode.Eating, b.Mode);
        Assert.Equal(["撑…撑不下了"], Lines(b.Drain()));
    }

    [Fact]
    public void StarvingPetIsGratefulAndComplains()
    {
        var b = Make();
        b.AutoHide = false;
        b.Hunger = 19;
        b.Start();
        Assert.Equal(35, b.WalkSpeed);   // 饿得走不动
        var e = Run(b, 65);
        Assert.Contains(Lines(e), s => PetBrain.HungryLines.Contains(s));
        b.Ate(handFed: false);
        Assert.Equal(["终于有饭吃了 T_T"], Lines(b.Drain()));
    }

    [Fact]
    public void HungerNagFollowsReminderFrequency()
    {
        static int Nags(ReminderFrequency f)
        {
            var b = Make();
            b.AutoHide = false;
            b.Hunger = 15;
            b.HungerNagInterval = f.HungerInterval();
            b.Start();
            return Lines(Run(b, 900)).Count(s => PetBrain.HungryLines.Contains(s));
        }
        int fewer = Nags(ReminderFrequency.Fewer), normal = Nags(ReminderFrequency.Normal), more = Nags(ReminderFrequency.More);
        Assert.True(fewer < normal && normal < more, $"{fewer} {normal} {more}");
        Assert.True(fewer <= 900 / 240 + 1);
        Assert.True(more >= 900 / 45 / 2);
    }

    [Fact]
    public void FoodTakenAwayStopsChase()
    {
        var b = Make();
        b.Start(); Run(b, 1);
        b.Tick(In(food: true));
        Assert.True(b.Mode == PetMode.Walking && b.Goal is WalkGoal.Food);
        b.Tick(In(food: false));
        Assert.Equal(PetMode.Idle, b.Mode);
    }

    [Fact]
    public void EatingFiles()
    {
        var b = Make();
        b.Hunger = 50;
        b.FileHover(true);
        Assert.Equal(PetMode.Excited, b.Mode);
        b.AteFiles(3);
        Assert.True(b.Hunger == 65 && b.Mode == PetMode.Eating);
        b.AteFiles(0);
        Assert.True(b.Hunger == 65 && b.Mode == PetMode.Idle);
        Assert.Equal("这个…咬不动", Lines(b.Drain()).Last());
    }

    [Fact]
    public void FileDraggedAwayCalmsDown()
    {
        var b = Make();
        b.FileHover(true);
        b.Drain();
        b.FileHover(false);
        Assert.Equal(PetMode.Idle, b.Mode);
        Assert.Equal([new PetEffect.HideBubble()], b.Drain());
    }

    // MARK: - 其它

    [Fact]
    public void LateNightNagWaitsUntilPetIsFree()
    {
        var b = Make();
        b.AutoHide = false;
        b.Start();
        Assert.DoesNotContain(Lines(Run(b, 35)), IsNag);   // 没有事件就不催
        b.BeginDrag();                                     // 正被拖着：先不说
        b.React(new PetEvent.LateNight());
        Assert.Empty(b.Drain());
        b.Released(new ReleaseOutcome.Thrown(0));
        var e = Run(b, 2);                                 // 落地闲下来了才说，而且只说一次
        Assert.Single(Lines(e), IsNag);
    }

    [Fact]
    public void WanderTargetStaysOnScreen()
    {
        var area = new RectD(0, 0, 800, 600);
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var b = Make(seed);
            b.AutoHide = false;
            b.Start();
            b.Tick(In()); b.Handle(new BodyEvent.Landed(0, true));
            for (int k = 0; k < 600; k++)
            {
                b.Tick(In(feetX: 790, area: area));
                if (b.Mode == PetMode.Walking && b.Goal is WalkGoal.Wander w)
                {
                    Assert.InRange(w.X, 60, 740);
                    b.Handle(new BodyEvent.Arrived());
                }
            }
        }
    }

    [Fact]
    public void SameSeedSameBehavior()
    {
        static List<string> Trace(ulong seed)
        {
            var b = Make(seed); b.AutoHide = false; b.Start();
            return Lines(Run(b, 300));
        }
        Assert.Equal(Trace(7), Trace(7));
        Assert.NotEmpty(Trace(7));
    }

    // MARK: - 摸头

    [Fact]
    public void RubbingBackAndForthCountsAsPetting()
    {
        var r = new RubDetector();
        int fired = 0;
        double x = 100;
        for (int i = 0; i < 60; i++)      // 1 秒内来回滑，每次 10 点
        {
            x += (i / 4) % 2 == 0 ? 10 : -10;
            if (r.Update(new PointD(x, 200), onHead: true, Frame)) fired++;
        }
        Assert.True(fired >= 1);
    }

    [Fact]
    public void MouseNotOnHeadIsNotPetting()
    {
        var r = new RubDetector();
        double x = 100;
        for (int i = 0; i < 240; i++)
        {
            x += (i / 4) % 2 == 0 ? 10 : -10;
            Assert.False(r.Update(new PointD(x, 200), onHead: false, Frame));
        }
    }

    [Fact]
    public void SlowHoverIsNotPetting()
    {
        var r = new RubDetector();
        double x = 100;
        for (int i = 0; i < 600; i++)     // 每帧 1 点，慢慢挪：衰减比积累快
        {
            x += 1;
            Assert.False(r.Update(new PointD(x, 200), onHead: true, Frame));
        }
    }

    // MARK: - 性格

    /// 黏人的不舍得走：25 秒不理它也不躲，75 秒才躲
    [Fact]
    public void ClingyWaitsLongerBeforeHiding()
    {
        var b = Make();
        b.Personality = PetPersonality.Clingy;
        b.Start();
        Run(b, 200, until: x => x.IsHidden);
        Assert.InRange(b.T, PetBrain.AutoHideDelay * 3, PetBrain.AutoHideDelay * 3 + 0.1);
    }

    /// 活泼的走得快、更爱溜达；慵懒的走得慢、更爱发呆
    [Fact]
    public void PersonalityChangesHowMuchItWanders()
    {
        static int Wanders(PetPersonality p)
        {
            var b = Make(7);
            b.Personality = p;
            b.AutoHide = false;
            b.Start();
            int n = 0;
            double end = b.T + 600;
            while (b.T < end)
            {
                b.Tick(In());
                if (b.Mode == PetMode.Falling) b.Handle(new BodyEvent.Landed(0, true));
                if (b.Mode is PetMode.Walking or PetMode.Rolling && b.Goal is WalkGoal.Wander) { n++; b.Handle(new BodyEvent.Arrived()); }
                if (b.Mode == PetMode.Sleeping && b.NapUntil == null) b.ToggleSleep();
                b.Drain();
            }
            return n;
        }
        int lively = Wanders(PetPersonality.Lively), easy = Wanders(PetPersonality.Easygoing), lazy = Wanders(PetPersonality.Lazy);
        Assert.True(lively > easy && easy > lazy, $"{lively} {easy} {lazy}");
        var b = Make();
        b.Personality = PetPersonality.Lively;
        Assert.True(b.WalkSpeed > 58);
        b.Personality = PetPersonality.Lazy;
        Assert.True(b.WalkSpeed < 58);
    }

    /// 慵懒的会自己打盹，过一会儿自己醒；别的性格不会
    [Fact]
    public void LazyNapsAndWakesUpByItself()
    {
        var b = Make(3);
        b.Personality = PetPersonality.Lazy;
        b.AutoHide = false;
        b.Start();
        var e = Run(b, 300, until: x => x.Mode == PetMode.Sleeping);
        Assert.True(b.Mode == PetMode.Sleeping && !b.ManualSleep);
        Assert.Contains("打个盹…", Lines(e));
        var e2 = Run(b, 40, until: x => x.Mode != PetMode.Sleeping);
        Assert.NotEqual(PetMode.Sleeping, b.Mode);
        Assert.Contains("睡饱啦~", Lines(e2));

        var easy = Make(3);
        easy.AutoHide = false;
        easy.Start();
        Run(easy, 300);
        Assert.NotEqual(PetMode.Sleeping, easy.Mode);
    }

    /// 黏人的亲密度涨得快、傲娇的慢；说的话也是自己的
    [Fact]
    public void PersonalityChangesAffectionAndLines()
    {
        static (double, string?) Pet(PetPersonality p)
        {
            var b = Make();
            b.Personality = p;
            b.Start();
            Run(b, 1);
            b.Petted();
            return (b.Stats.Affection, Lines(b.Drain()).LastOrDefault());
        }
        double baseline = Pet(PetPersonality.Easygoing).Item1;
        Assert.True(Pet(PetPersonality.Clingy).Item1 > baseline);
        Assert.True(Pet(PetPersonality.Tsundere).Item1 < baseline);
        var (_, line) = Pet(PetPersonality.Tsundere);
        Assert.Contains(line, PetPersonality.Tsundere.PetLines());
        foreach (var p in Enum.GetValues<PetPersonality>())
        {
            Assert.True(p.IdleLines().Length > 0 && p.PetLines().Length > 0 && p.PokeLines().Length > 0 && p.EatLines().Length > 0);
            Assert.True(p.Title().Length > 0 && p.Blurb().Length > 0 && p.Sample().Length > 0);
        }
    }

    // MARK: - 新动作

    /// 闲着的时候会坐下、趴着、打滚、伸懒腰；慵懒的趴得多，活泼的滚得多
    [Fact]
    public void IdlePetDoesTheNewActions()
    {
        static Dictionary<PetMode, int> Count(PetPersonality p)
        {
            var b = Make(3);
            b.Personality = p;
            b.AutoHide = false;
            b.Start();
            var n = new Dictionary<PetMode, int>();
            var last = b.Mode;
            double end = b.T + 1800;
            while (b.T < end)
            {
                b.Tick(In());
                if (b.Mode != last) { n[b.Mode] = n.GetValueOrDefault(b.Mode) + 1; last = b.Mode; }
                if (b.Mode == PetMode.Falling) b.Handle(new BodyEvent.Landed(0, true));
                if (b.Mode is PetMode.Walking or PetMode.Rolling && b.Goal is WalkGoal.Wander) b.Handle(new BodyEvent.Arrived());
                if (b.Mode == PetMode.Sleeping && b.NapUntil == null) b.ToggleSleep();
                b.Drain();
            }
            return n;
        }
        var easy = Count(PetPersonality.Easygoing);
        var lazy = Count(PetPersonality.Lazy);
        var lively = Count(PetPersonality.Lively);
        foreach (var m in new[] { PetMode.Sitting, PetMode.Lying, PetMode.Rolling, PetMode.Stretching })
            Assert.True(easy.GetValueOrDefault(m) > 0, $"{m}");
        Assert.True(lazy.GetValueOrDefault(PetMode.Lying) > lively.GetValueOrDefault(PetMode.Lying));
        Assert.True(lively.GetValueOrDefault(PetMode.Rolling) > lazy.GetValueOrDefault(PetMode.Rolling));
    }

    /// 坐着、趴着时有吃的照样去吃；时间到了自己起来
    [Fact]
    public void RestingPetGetsUpForFoodAndByItself()
    {
        var b = Make(3);
        b.AutoHide = false;
        b.Start();
        Run(b, 600, until: x => x.Mode == PetMode.Lying);
        Assert.Equal(PetMode.Lying, b.Mode);
        b.Tick(In(food: true));
        Assert.True(b.Mode == PetMode.Walking && b.Goal is WalkGoal.Food);
        Run(b, 600, until: x => x.Mode == PetMode.Sitting);
        Assert.Equal(PetMode.Sitting, b.Mode);
        double d = b.ModeDuration;
        Run(b, d + 1, until: x => x.Mode != PetMode.Sitting);
        Assert.True(b.Mode is PetMode.Idle or PetMode.Stretching);
    }

    /// 睡醒先伸懒腰，伸完回到发呆
    [Fact]
    public void StretchesAfterWaking()
    {
        var b = Make();
        b.AutoHide = false;
        b.Start(); Run(b, 1);
        b.ToggleSleep(); b.ToggleSleep();
        Assert.Equal(PetMode.Stretching, b.Mode);
        Run(b, PetBrain.StretchLength + 0.05);
        Assert.True(b.Mode != PetMode.Stretching || b.ModeTime < 0.1);
    }

    /// 站在窗口顶上时，大多数时候只在这条边上走；打滚一定不滚下去
    [Fact]
    public void WandersWithinTheWindowTopItStandsOn()
    {
        var b = Make(5);
        b.Personality = PetPersonality.Lively;
        b.AutoHide = false;
        b.Start();
        int inside = 0, outside = 0;
        (double Lo, double Hi) span = (400, 700);
        double end = b.T + 1200;
        while (b.T < end)
        {
            b.Tick(In(feetX: 550, span: span));
            if (b.Mode == PetMode.Falling) b.Handle(new BodyEvent.Landed(0, true));
            if (b.Goal is WalkGoal.Wander w && b.Mode is PetMode.Walking or PetMode.Rolling)
            {
                if (w.X >= span.Lo && w.X <= span.Hi) inside++;
                else { outside++; Assert.Equal(PetMode.Walking, b.Mode); }
                b.Handle(new BodyEvent.Arrived());
            }
            b.Drain();
        }
        Assert.True(inside > outside * 3 && outside > 0, $"{inside} {outside}");
    }

    /// 旁边有跳得上去的窗口：有时会跳上去，站在窗口上时不再往别的窗口跳
    [Fact]
    public void JumpsOntoNearbyWindow()
    {
        static int Jumps((double, double)? span)
        {
            var b = Make(9);
            b.Personality = PetPersonality.Lively;
            b.AutoHide = false;
            b.Start();
            int n = 0;
            double end = b.T + 600;
            var target = new PointD(800, 300);
            while (b.T < end)
            {
                b.Tick(In(span: span, jump: target));
                var e = b.Drain();
                if (e.Contains(new PetEffect.Jump(target))) { n++; Assert.Equal(PetMode.Falling, b.Mode); }
                if (b.Mode == PetMode.Falling) b.Handle(new BodyEvent.Landed(0, true));
                if (b.Mode is PetMode.Walking or PetMode.Rolling && b.Goal is WalkGoal.Wander) b.Handle(new BodyEvent.Arrived());
            }
            return n;
        }
        Assert.True(Jumps(null) > 0);
        Assert.Equal(0, Jumps((400, 900)));
    }

    /// 聊天框开着：躲着的出来、睡着的醒来；一直站着听，不走、不躲边、不睡、不催；关了接着玩
    [Fact]
    public void ListeningStaysPutAndQuiet()
    {
        static bool Nag(string s) => PetBrain.NagLines.Contains(s) || PetBrain.HungryLines.Contains(s);
        var d = DockedBrain();
        d.StartListening();
        Assert.True(d.Drain().Contains(new PetEffect.Undock()) && d.Listening && !d.IsHidden);

        var s = Make();
        s.Start();
        Run(s, 1);
        s.ToggleSleep();
        s.Drain();
        Assert.Equal(PetMode.Sleeping, s.Mode);
        s.StartListening();
        Assert.NotEqual(PetMode.Sleeping, s.Mode);
        Assert.Equal(["嗯？你叫我？"], Lines(s.Drain()));

        var b = Make(3);
        b.Start();
        b.StartListening();
        b.React(new PetEvent.LateNight());
        var e = Run(b, 300);                                     // 五分钟：比躲边、发呆的时间都长
        Assert.DoesNotContain(e, x => x is PetEffect.Jump);
        Assert.DoesNotContain(Lines(e), Nag);
        Assert.True(b.Mode is not (PetMode.Walking or PetMode.Rolling or PetMode.Sleeping) && !b.IsHidden);
        b.StopListening();
        Assert.Contains(Lines(Run(b, 2)), Nag);                  // 关了以后该催的接着催
    }

    // MARK: - 大脑更新属性（Mac 版 StatsTests 里的）

    [Fact]
    public void PettingAndFeedingRaiseAffectionAndCounters()
    {
        var b = Make(3);
        b.Petted();
        b.Petted();
        b.Ate(handFed: true);
        b.Ate(handFed: false);
        b.AteFiles(4);
        Assert.Equal(2, b.Stats.TimesPetted);
        Assert.Equal(2, b.Stats.FoodsEaten);
        Assert.Equal(4, b.Stats.FilesEaten);
        Assert.Equal(2 + 2 + 3 + 1, b.Stats.Affection);
    }

    [Fact]
    public void AffectionCapsAt100()
    {
        var b = Make(3);
        b.Stats.Affection = 99;
        b.Petted();
        Assert.Equal(100, b.Stats.Affection);
    }

    [Fact]
    public void RestoredStatsDriveBehavior()
    {
        var b = Make(3);
        b.Stats = new PetStats { Hunger = 10 };
        Assert.Equal(10, b.Hunger);
        Assert.Equal(35, b.WalkSpeed);                            // 读回来的饿肚子状态马上生效
    }
}
