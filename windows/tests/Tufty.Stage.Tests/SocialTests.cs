using Tufty.Core;

namespace Tufty.Stage.Tests;

/// 照着 Mac 版 Tests/PetStageTests/SocialTests.swift 翻的
public class SocialTests
{
    static SocialPet Pet(int id, double x, PetMode mode = PetMode.Idle, WalkGoal? goal = null, nint? surface = null,
                         double y = 0, bool grounded = true) =>
        new(id, x, y, 90, surface, grounded, mode, goal ?? new WalkGoal.Wander(0), 60, 1380);

    static readonly Dictionary<Social.Pair, double> NoPairs = [];
    static readonly Dictionary<int, double> NoPets = [];

    // MARK: - 碰到

    /// 身子挨上了才算碰到；走过去的那只先开口
    [Fact]
    public void MeetWhenTouching()
    {
        Assert.Empty(Social.Meetings([Pet(1, 100), Pet(2, 300)], 100, NoPairs, NoPets));
        var m = Social.Meetings([Pet(1, 100), Pet(2, 180, PetMode.Walking)], 100, NoPairs, NoPets);
        Assert.Equal([(2, 1)], m);
    }

    /// 不在同一个地面上（一只在窗口上、一只在地上；或者在空中）不算
    [Fact]
    public void MeetOnlyOnSameGround()
    {
        Assert.Empty(Social.Meetings([Pet(1, 100), Pet(2, 150, surface: 7, y: 400)], 100, NoPairs, NoPets));
        Assert.Empty(Social.Meetings([Pet(1, 100), Pet(2, 150, grounded: false)], 100, NoPairs, NoPets));
        Assert.Single(Social.Meetings([Pet(1, 100, surface: 7), Pet(2, 150, surface: 7)], 100, NoPairs, NoPets));
    }

    /// 忙着的、刚打过招呼的（这一对 90 秒内、这一只 20 秒内）不打
    [Fact]
    public void MeetCooldownsAndBusy()
    {
        var pair = new Dictionary<Social.Pair, double> { [new Social.Pair(1, 2)] = 50 };
        Assert.Empty(Social.Meetings([Pet(1, 100), Pet(2, 150)], 100, pair, NoPets));
        Assert.Single(Social.Meetings([Pet(1, 100), Pet(2, 150)], 141, pair, NoPets));
        Assert.Empty(Social.Meetings([Pet(1, 100), Pet(2, 150)], 100, NoPairs, new Dictionary<int, double> { [2] = 90 }));
        Assert.Empty(Social.Meetings([Pet(1, 100, PetMode.Sleeping), Pet(2, 150)], 100, NoPairs, NoPets));
        Assert.Empty(Social.Meetings([Pet(1, 100, PetMode.Walking, new WalkGoal.Food()), Pet(2, 150)], 100, NoPairs, NoPets));
    }

    /// 三只挤在一起：每只最多一对，最近的两只先
    [Fact]
    public void MeetEachPetOnce()
    {
        var m = Social.Meetings([Pet(1, 100), Pet(2, 160), Pet(3, 200)], 100, NoPairs, NoPets);
        Assert.Single(m);
        Assert.Equal(new HashSet<int> { 2, 3 }, [m[0].First, m[0].Second]);
    }

    // MARK: - 分食物

    /// 两份两只：各吃各的（不两只都冲向最近那份）
    [Fact]
    public void FoodSplitsBetweenPets()
    {
        // 两只都离 500 那份最近；但 1 离 200 更近，所以 1 去 200、2 去 500
        var t = Social.AssignFood([(300, true), (520, true)], [500, 200]);
        Assert.Equal([1, 0], t);
        Assert.Equal([false, false], Social.Racing(t));
    }

    /// 一份两只：都去，抢；不想吃的（睡着的）不去
    [Fact]
    public void SingleFoodIsRaced()
    {
        var t = Social.AssignFood([(100, true), (900, true), (400, false)], [500]);
        Assert.Equal([0, 0, null], t);
        Assert.Equal([true, true, false], Social.Racing(t));
        Assert.Equal([null], Social.AssignFood([(1, true)], []));
    }

    // MARK: - 挨着睡

    /// 同一个地面上有同伴在睡：去它靠自己这边；那边有人了换另一边；两边都有人就不去
    [Fact]
    public void SleepSpotBesideSleeper()
    {
        var sleeper = Pet(2, 600, PetMode.Sleeping);
        var me = Pet(1, 200);
        double spot = Social.SleepSpot(me, [me, sleeper])!.Value;
        Assert.True(spot < 600 && spot > 520);             // 左边，挤一挤（比两个半身宽近）
        var left = Pet(3, spot, PetMode.Sleeping);
        double other = Social.SleepSpot(me, [me, sleeper, left])!.Value;
        Assert.True(other < spot);                         // 最近的睡着的现在是 3（在左边）：去 3 的左边
        var right = Pet(4, 600 + (600 - spot));
        Assert.Null(Social.SleepSpot(me, [me, sleeper, right, Pet(5, spot, PetMode.Walking, new WalkGoal.Snuggle(spot))]));
    }

    /// 没有在睡的、不在同一个地面上、太远、自己在空中：都没有
    [Fact]
    public void NoSleepSpot()
    {
        var me = Pet(1, 200);
        Assert.Null(Social.SleepSpot(me, [me, Pet(2, 600)]));
        Assert.Null(Social.SleepSpot(me, [me, Pet(2, 600, PetMode.Sleeping, surface: 3, y: 300)]));
        Assert.Null(Social.SleepSpot(me, [me, Pet(2, 1200, PetMode.Sleeping)]));
        Assert.Null(Social.SleepSpot(Pet(1, 200, grounded: false), [Pet(2, 600, PetMode.Sleeping)]));
        // 靠墙那边放不下：去另一边
        var wall = new SocialPet(1, 900, Width: 90, Lo: 60, Hi: 1380);
        Assert.True(Social.SleepSpot(wall, [wall, Pet(2, 1360, PetMode.Sleeping)]) < 1360);
    }

    /// 你离开了：同一个地面上 id 最小的先睡，别的等它；已经有在睡的就不用等
    [Fact]
    public void WhoWaitsWhenUserLeaves()
    {
        SocialPet a = Pet(1, 200), b = Pet(2, 400), c = Pet(3, 1300);
        Assert.False(Social.WaitsForBuddy(a, [a, b]));
        Assert.True(Social.WaitsForBuddy(b, [a, b]));
        Assert.False(Social.WaitsForBuddy(c, [a, c]));     // 太远：不等
        Assert.False(Social.WaitsForBuddy(b, [Pet(1, 200, PetMode.Sleeping), b]));
    }
}
