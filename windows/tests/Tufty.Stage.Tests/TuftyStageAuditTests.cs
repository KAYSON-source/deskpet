using Tufty.Core;

namespace Tufty.Stage.Tests;

/// Mac 审计（Tests/PetStageTests/TuftyStageAuditTests.swift、StageTests.previewDoesNotAffectLiveState）查出来的，
/// Windows 这边同名的测试。坐标和 Mac 一样（y 朝上，缩放 100%）
public class TuftyStageAuditTests
{
    const double Frame = 1.0 / 60;
    static readonly Box Area = new(0, 0, 1440, 900);
    static readonly ScreenInfo Screen = new(1, "TEST", Area, Area, 96, true, 60);
    static readonly Box Shape = new(-45, 0, 45, 145);

    /// 食物在屏幕最边上（x = 5）：走到够得着的地方就能吃到，不往屏幕外走
    [Fact]
    public void EdgeFoodIsReachable()
    {
        var b = new PetBody();
        b.Place(new Vec(200, 0), Screen);
        bool ate = false;
        for (int i = 0; i < 600 && !ate; i++)
            ate = b.Step(Frame, i * Frame, PetMode.Walking, new WalkGoal.Food(), Screen, Shape, walkSpeed: 95, foodX: 5)
                .Any(e => e is BodyEvent.ReachedFood);
        Assert.True(ate, $"食物在 x=5，脚在 x={b.Feet.X}");
        Assert.True(b.Feet.X >= 0, $"走到屏幕外了：{b.Feet.X}");
    }

    /// 站在窗口顶上，食物在地上正下方：不能隔空吃到，要先下来
    [Fact]
    public void FloorFoodUnderWindow()
    {
        var b = new PetBody();
        var top = new Platform(1, 350, 100, 800, 100);
        b.Place(new Vec(300, 360), Screen);
        for (int i = 0; i < 120 && b.Perch == null; i++)
            b.Step(Frame, i * Frame, PetMode.Falling, null, Screen, Shape, platforms: [top]);
        Assert.NotNull(b.Perch);
        var events = b.Step(Frame, 2, PetMode.Walking, new WalkGoal.Food(), Screen, Shape, foodX: 300, platforms: [top]);
        Assert.DoesNotContain(events, e => e is BodyEvent.ReachedFood);
        Assert.Null(b.Perch);   // 离开了顶边，往下掉
        Assert.True(b.Feet.Y < 350, $"脚还在 y={b.Feet.Y}");
    }

    /// 一个窗口横跨两块屏幕：两边的顶边都能站
    [Fact]
    public void BothDisplaysHavePerches()
    {
        var second = new Box(Area.MaxX, 0, Area.MaxX + Area.Width, Area.MaxY);
        var window = new PlatformFinder.Win(1, new Box(1200, 50, 1680, 350));
        var tops = PlatformFinder.Find([window], [Area, second], 200);
        Assert.Contains(tops, t => t.Contains(1300));
        Assert.Contains(tops, t => t.Contains(1560));
        Assert.Single(tops);   // 接成一整段
    }

    /// 设置里的「演示一下」：不记进今天的小事，不进真的免打扰；真的状态优先，演示收尾撤不掉它
    [Fact]
    public void PreviewDoesNotAffectLiveState()
    {
        var stage = new Stage(new EventBus(), new FakeDesktop());
        int count = 0;
        stage.OnTally = (_, n) => count += n;
        stage.Preview(PetLink.Downloads);
        stage.Preview(PetLink.Screenshot);
        Assert.Equal(0, count);
        stage.Dispatch(new Happening.Downloaded("two", "/tmp/example", 2), force: true);
        Assert.Equal(2, count);
        stage.Preview(PetLink.Pomodoro);
        Assert.DoesNotContain(QuietReason.Focus, stage.Quiet.Reasons);
        stage.Dispatch(new Happening.FocusStarted(), force: true);
        stage.Preview(PetLink.Pomodoro);
        Assert.Contains(QuietReason.Focus, stage.Quiet.Reasons);
        stage.Dispatch(new Happening.FocusEnded(), force: true);
        Assert.DoesNotContain(QuietReason.Focus, stage.Quiet.Reasons);
    }

    /// 同一只不放两份
    [Fact]
    public void SamePetIsAddedOnce()
    {
        var stage = new Stage(new EventBus(), new FakeDesktop());
        var id = Guid.NewGuid();
        var a = stage.Add(id, "一号", null, PetStyle.Hoodie);
        var b = stage.Add(id, "一号", null, PetStyle.Hoodie);
        Assert.Same(a, b);
        Assert.Single(stage.Actors);
    }
}
