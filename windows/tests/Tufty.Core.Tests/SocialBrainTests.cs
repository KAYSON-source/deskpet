using static Tufty.Core.Tests.B;

namespace Tufty.Core.Tests;

/// 照着 Mac 版 Tests/PetCoreTests/SocialBrainTests.swift 翻的：几只桌宠之间
public class SocialBrainTests
{
    static readonly PetEffect.Burst Angry = new("💢", 1, 20, 40);

    /// 碰到同伴：先停下来，到时间挥手、说一句带名字的招呼；回应的说回应的话
    [Fact]
    public void GreetsAfterDelay()
    {
        PetBrain a = Standing(), b = Standing(seed: 2);
        Assert.True(a.Meet("阿呆"));
        Assert.True(b.Meet("小胖墩", delay: 0.7, reply: true));
        var ea = Tick(a, 0.05);
        Assert.Equal(PetMode.Happy, a.Mode);
        Assert.Contains(new PetEffect.Burst("👋", 1, 22, 40), ea);
        Assert.Contains(Lines(ea).FirstOrDefault() ?? "", PetPersonality.Easygoing.GreetLines("阿呆"));
        // 回应的那只：0.7 秒内停着不动、不说话
        var early = Tick(b, 0.5);
        Assert.True(b.Mode == PetMode.Idle && Lines(early).Count == 0);
        var late = Tick(b, 0.3);
        Assert.Equal(PetMode.Happy, b.Mode);
        Assert.Contains(Lines(late).FirstOrDefault() ?? "", PetPersonality.Easygoing.ReplyLines());
    }

    /// 正忙着（睡觉、吃东西、去吃的路上）就不理
    [Fact]
    public void BusyPetsDoNotGreet()
    {
        var b = Standing();
        b.ToggleSleep(); b.Drain();
        Assert.False(b.Meet("阿呆"));
        var c = Standing();
        Tick(c, Frame, In(food: true));
        Assert.True(c.Mode == PetMode.Walking && c.Goal is WalkGoal.Food);
        Assert.False(c.Meet("阿呆"));
        Assert.True(PetBrain.CanMeet(PetMode.Walking, new WalkGoal.Wander(10)));
        Assert.False(PetBrain.CanMeet(PetMode.Walking, new WalkGoal.Snuggle(10)));
        Assert.False(PetBrain.CanMeet(PetMode.Eating, new WalkGoal.Wander(0)));
    }

    /// 有同伴抢同一份：跑得更快；被抢先吃掉了生气，抢赢的得意
    [Fact]
    public void RacingForFood()
    {
        var b = Standing();
        Tick(b, Frame, In(food: true));
        double normal = b.WalkSpeed;
        Tick(b, Frame, In(food: true, racing: true));
        Assert.True(b.Racing && b.WalkSpeed > normal * 1.2);
        b.LostFood("阿呆", handFed: false);
        var e = b.Drain();
        Assert.True(b.Mode == PetMode.Idle && !b.Racing);
        Assert.Contains(Angry, e);
        Assert.Contains(Lines(e).FirstOrDefault() ?? "", PetPersonality.Easygoing.LostFoodLines("阿呆"));

        var w = Standing(seed: 3, PetPersonality.Tsundere);
        w.Ate(handFed: false, beat: "阿呆");
        Assert.Contains(Lines(w.Drain()).FirstOrDefault() ?? "", PetPersonality.Tsundere.WinLines("阿呆"));
    }

    /// 挤在吃的那只身上：先退开，退到了再嘟囔
    [Fact]
    public void LoserStepsBackBeforeComplaining()
    {
        var b = Standing();
        Tick(b, Frame, In(food: true));
        b.LostFood("阿呆", handFed: false, feetX: 500, eaterX: 520);
        var now = b.Drain();
        Assert.True(b.Mode == PetMode.Walking && b.Goal == new WalkGoal.Wander(500 - PetBrain.BackOff));
        Assert.True(Lines(now).Count == 0 && now.Contains(Angry));
        Assert.Empty(Lines(Tick(b, 1)));       // 还在退
        b.Handle(new BodyEvent.Arrived());
        var later = Tick(b, Frame);
        Assert.Contains(Lines(later).FirstOrDefault() ?? "", PetPersonality.Easygoing.LostFoodLines("阿呆"));
    }

    /// 你把吃的喂给了同伴：说「偏心」；没在去吃的路上就不在意
    [Fact]
    public void HandFeedingTheOtherIsUnfair()
    {
        var b = Standing();
        Tick(b, Frame, In(food: true));
        b.LostFood("阿呆", handFed: true);
        Assert.Contains(Lines(b.Drain()).FirstOrDefault() ?? "", new[] { "偏心!", "我也要!", "怎么只喂阿呆…" });
        var idle = Standing();
        idle.LostFood("阿呆", handFed: true);
        Assert.True(idle.Drain().Count == 0 && idle.Mode == PetMode.Idle);
    }

    /// 慵懒的看到同伴在睡，走过去挨着睡下（你在的时候只是打个盹，过一会儿自己醒）
    [Fact]
    public void LazyJoinsSleepingBuddy()
    {
        var b = Standing(seed: 5, PetPersonality.Lazy);
        var input = In(feetX: 300, sleepSpot: 420);
        bool went = false;
        for (int k = 0; k < 60 * 60; k++)
        {
            b.Tick(input); b.Drain();
            if (b.Mode == PetMode.Walking && b.Goal is WalkGoal.Snuggle s) { Assert.Equal(420, s.X); went = true; break; }
            if (b.Mode is PetMode.Walking or PetMode.Rolling) b.Handle(new BodyEvent.Arrived());
            if (b.Mode == PetMode.Falling) b.Handle(new BodyEvent.Landed(0, true));
        }
        Assert.True(went);
        b.Handle(new BodyEvent.Arrived());
        var e = b.Drain();
        Assert.True(b.Mode == PetMode.Sleeping && b.Snuggling);
        Assert.Contains(Lines(e).FirstOrDefault() ?? "", PetPersonality.Lazy.SnuggleLines());
        Assert.NotNull(b.NapUntil);
        Tick(b, 41);
        Assert.True(b.Mode != PetMode.Sleeping && !b.Snuggling);
    }

    /// 走在去挨着睡的路上，同伴醒了：不去了
    [Fact]
    public void SnuggleCancelledWhenBuddyWakes()
    {
        var b = Standing();
        b.React(new PetEvent.UserAway());
        Tick(b, Frame, In(sleepSpot: 500));
        Assert.True(b.Mode == PetMode.Walking && b.Goal == new WalkGoal.Snuggle(500));
        Tick(b, Frame, In(sleepSpot: 510));
        Assert.Equal(new WalkGoal.Snuggle(510), b.Goal);      // 跟着位置走
        Tick(b, Frame, In());
        Assert.Equal(PetMode.Idle, b.Mode);
    }

    /// 你离开了：有同伴在等它先睡 → 先不睡（最多等 8 秒）；同伴睡下了 → 挨过去；没人可等 → 直接睡
    [Fact]
    public void WaitsForBuddyWhenUserLeaves()
    {
        var b = Standing();
        b.React(new PetEvent.UserAway());
        Tick(b, 3, In(waitForBuddy: true));
        Assert.Equal(PetMode.Idle, b.Mode);
        Tick(b, Frame, In(sleepSpot: 640, waitForBuddy: false));
        Assert.True(b.Mode == PetMode.Walking && b.Goal == new WalkGoal.Snuggle(640));

        var c = Standing();
        c.React(new PetEvent.UserAway());
        Tick(c, PetBrain.WaitForBuddyLimit + 0.5, In(waitForBuddy: true));
        Assert.Equal(PetMode.Sleeping, c.Mode);            // 等不到就自己睡

        var d = Standing();
        d.React(new PetEvent.UserAway());
        Tick(d, Frame);
        Assert.True(d.Mode == PetMode.Sleeping && !d.Snuggling);
    }

    /// 每种性格都有完整的台词
    [Fact]
    public void SocialLinesForEveryPersonality()
    {
        foreach (var p in Enum.GetValues<PetPersonality>())
        {
            Assert.True(p.GreetLines("x").Length > 0 && p.ReplyLines().Length > 0 && p.RaceLines().Length > 0);
            Assert.True(p.LostFoodLines("x").Length > 0 && p.WinLines("x").Length > 0 && p.SnuggleLines().Length > 0);
            Assert.InRange(p.SnuggleChance(), 0.0001, 0.9999);
        }
    }
}
