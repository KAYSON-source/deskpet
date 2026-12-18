using Tufty.Core;

namespace Tufty.Stage.Tests;

/// 编好的指针路线（不动真鼠标）
sealed class ScriptedPointer : IPointerSource
{
    public Vec At = new(700, 500);
    public List<PointerClick> Clicks = [];
    public bool Stopped;
    public PointerInput Read(double now)
    {
        var c = Clicks.ToArray();
        Clicks.Clear();
        return new PointerInput(At, c, false);
    }
    public void Stop() => Stopped = true;
}

/// 舞台上的鼠标跟班（Mac 版 Stage / PetController 里 follower 那几处，加上 Windows 的窗口）。假桌面上跑
public class StageTagalongTests
{
    static (Stage Stage, FakeDesktop Desk, ScriptedPointer Ptr) Make()
    {
        var desk = new FakeDesktop();
        var ptr = new ScriptedPointer();
        var stage = new Stage(new EventBus(), desk) { TagalongPointer = () => ptr };
        return (stage, desk, ptr);
    }

    static FakeWindow Win(FakeDesktop d, nint h) => d.Created.First(w => w.Handle == h);

    /// 去当跟班：桌面上的窗口收起来，跟班的窗口出来（点得穿），从桌面上的位置跑到指针旁边坐下；
    /// 换回桌面：从跟班那儿掉回去
    [Fact]
    public void FollowAndComeBack()
    {
        var (stage, desk, ptr) = Make();
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie);
        desk.Run(stage, 1);
        stage.SetFollower(a);
        var t = stage.Tagalong!;
        Assert.True(a.IsFollowing && !a.WindowVisible && t.Shown && t.WindowVisible && t.ClickThrough);
        Assert.Same(a, stage.Follower);
        desk.Run(stage, 3);
        Assert.Equal(TagPose.Sit, t.Motion.Pose);
        Assert.Equal(t.Motion.Spot(ptr.At), t.Feet);
        // 窗口框住了它
        var f = Win(desk, t.WindowHandle).Frame;
        Assert.True(f.MinX <= t.BodyRect.MinX && f.MaxX >= t.BodyRect.MaxX && f.MinY <= t.BodyRect.MinY && f.MaxY >= t.BodyRect.MaxY);
        // 跟班画出来了：有不透明的像素
        using var img = t.Snapshot()!;
        using var bmp = SkiaSharp.SKBitmap.FromImage(img);
        Assert.Contains(bmp.Pixels, p => p.Alpha > 200);
        // 换回桌面
        var at = t.Feet;
        stage.SetFollower(null);
        Assert.True(!a.IsFollowing && a.WindowVisible && stage.Tagalong == null && ptr.Stopped);
        Assert.True(Math.Abs(a.Feet.X - at.X) < 1);
        desk.Run(stage, 3);
        Assert.Equal(25, a.Feet.Y, 1);                  // 掉回地面
    }

    /// 尺寸跟着「跟班大小」和「桌宠大小」变（中 = 桌宠的 35%）
    [Fact]
    public void SizeFollowsSettings()
    {
        var (stage, desk, _) = Make();
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie);
        stage.SetFollower(a);
        desk.Run(stage, 0.2);
        var t = stage.Tagalong!;
        Assert.Equal(0.35, t.Scale, 3);
        double w = t.Motion.Size.X;
        stage.TagalongSize = TagalongSize.Large;
        desk.Run(stage, 0.1);
        Assert.Equal(0.5, t.Scale, 3);
        Assert.Equal(w / 0.35 * 0.5, t.Motion.Size.X, 1);
        stage.PetScale = 1.5;
        Assert.Equal(0.75, t.Scale, 3);
    }

    /// 全部隐藏、全屏、开视频会议时跟班先不露面；结束了回来
    [Fact]
    public void PausesWhenHiddenFullscreenOrMeeting()
    {
        var (stage, desk, _) = Make();
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie);
        stage.SetFollower(a);
        var t = stage.Tagalong!;
        stage.SetConcealed(true);
        Assert.False(t.Shown || t.WindowVisible);
        stage.SetConcealed(false);
        Assert.True(t.Shown);
        stage.TestFullscreen = true; stage.CheckFullscreenNow();
        Assert.False(t.Shown);
        stage.TestFullscreen = false; stage.CheckFullscreenNow();
        Assert.True(t.Shown);
        stage.Dispatch(new Happening.MeetingStarted("Zoom"), force: true);
        Assert.False(t.Shown);
        stage.Dispatch(new Happening.MeetingEnded(), force: true);
        Assert.True(t.Shown);
        // 藏起来的跟班不更新（不动）
        stage.SetConcealed(true);
        var before = t.Feet;
        desk.Run(stage, 0.5);
        Assert.Equal(before, t.Feet);
    }

    /// 说的话冒在跟班旁边（桌面上那只的窗口收着，不说）；摸不到的几样不做
    [Fact]
    public void SpeaksThroughTagalong()
    {
        var (stage, desk, ptr) = Make();
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie);
        stage.SetFollower(a);
        desk.Run(stage, 1.5);
        var t = stage.Tagalong!;
        a.Say("普通问候", flavored: false);
        Assert.Equal("普通问候", t.BubbleText);
        desk.Run(stage, 0.3);
        Assert.Equal("普通问候", t.BubbleText);
        // 普通问候和有保护时长的问候都要在后续帧显示。
        a.SayImportant("你好呀", 2.8, flavored: false);
        desk.Run(stage, 0.3);
        Assert.Equal("你好呀", t.BubbleText);
        Assert.Null(a.BubbleText);
        var bf = t.BubbleFrame!.Value;
        // 气泡不压着箭头尖
        Assert.False(bf.Contains(ptr.At));
        // 窗口把气泡也框进去
        var f = Win(desk, t.WindowHandle).Frame;
        Assert.True(f.MinX <= bf.MinX && f.MaxX >= bf.MaxX && f.MinY <= bf.MinY && f.MaxY >= bf.MaxY, $"{f} {bf}");
        // 跟班时：哄睡、躲边、叫回来都不管用
        a.ToggleSleep(); a.ToggleHide(); a.Recall(new Vec(100, 300));
        Assert.True(a.Mode != PetMode.Sleeping && !a.IsHidden && a.IsFollowing);
        Assert.Equal(a.BodyFrame, t.BodyRect);
    }

    /// 联动不派跟班；桌面上没别的了就在跟班旁边说一声。投喂直接喂（不掉食物）
    [Fact]
    public void LinksAndFood()
    {
        var (stage, desk, _) = Make();
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie);
        var b = stage.Add(null, "二号", null, PetStyle.Hoodie);
        desk.Run(stage, 1);
        stage.SetFollower(a);
        desk.Run(stage, 1);
        stage.Dispatch(new Happening.Screenshot(), force: true);
        Assert.All(stage.LastDispatch, d => Assert.Same(b, d.Pet));
        Assert.NotEmpty(stage.LastDispatch);
        stage.Remove(b);
        stage.ResetLinkCooldowns();
        stage.Dispatch(new Happening.Screenshot(), force: true);
        Assert.Same(a, Assert.Single(stage.LastDispatch).Pet);
        Assert.Equal(Text.One("tagalong.screenshot"), stage.Tagalong!.LastSaid);
        double hunger = a.Hunger;
        a.Stats = new PetStats { Hunger = 30 };
        stage.SpawnFood();
        Assert.Equal(0, stage.FoodCount);
        Assert.True(a.Hunger > 30);
    }

    /// 当跟班的那只被删了：跟班一起没了；换一只当跟班：原来那只回桌面
    [Fact]
    public void RemoveAndSwitch()
    {
        var (stage, desk, _) = Make();
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie);
        var b = stage.Add(null, "二号", null, PetStyle.Hoodie);
        stage.SetFollower(a);
        desk.Run(stage, 0.5);
        stage.SetFollower(b);
        Assert.True(!a.IsFollowing && a.WindowVisible && b.IsFollowing && !b.WindowVisible && stage.Follower == b);
        stage.Remove(b);
        Assert.Null(stage.Tagalong);
        Assert.Null(stage.Follower);
        stage.SetFollower(b);                            // 已经不在舞台上：不理
        Assert.Null(stage.Tagalong);
    }

    /// 跟班坐着不动时舞台降帧率；跑起来回到 60
    [Fact]
    public void FrameRate()
    {
        var (stage, desk, ptr) = Make();
        var a = stage.Add(null, "一号", null, PetStyle.Hoodie);
        // 帧率断言从固定的跟班起点开始，避免桌面随机散步改变追赶距离。
        a.Recall(new Vec(600, 500));
        stage.SetFollower(a);
        desk.Run(stage, 4);
        Assert.True(stage.Tagalong!.IsCalm);
        Assert.True(stage.Step(desk.Now += 1.0 / 60) <= 30);
        ptr.At = new Vec(200, 300);
        Assert.Equal(60, stage.Step(desk.Now += 1.0 / 60));
    }
}
