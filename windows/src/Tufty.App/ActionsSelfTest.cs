using SkiaSharp;
using Tufty.Core;
using Tufty.UI;
using Tufty.Stage;
using Tufty.Stage.Interop;
using Tufty.Stage.SelfTest;

namespace Tufty.App;

/// `Tufty --self-test-actions [--out <文件夹>]`：照着 Mac 版 Sources/DeskPetApp/SelfTestActions.swift 翻的。
///
/// 自己开一个测试窗口（不抢焦点），让第一只桌宠掉上去、坐着晃腿、跟着窗口挪、走出边掉下来、跳回去、
/// 窗口关掉掉下来、关掉设置掉下来；然后两只碰到打招呼、抢一份食物、挨着睡；再演示电脑联动。
/// 不模拟鼠标键盘（直接指挥桌宠），只截 Tufty 自己的窗口，只能在数据副本上跑。
///
/// Mac 自测里还有的几节放在以后：表情、装扮（W2 画法）；真的传感器、番茄钟、下载文件夹、日历、打字（W5）
/// 给了 --photo 的话还走一遍新建向导和重新修图（真的抠图，照片只在本机处理）
sealed partial class ActionsSelfTest(TuftyApp app, string outDir, string? photo = null) : SelfTestScript(app, outDir, "Tufty 动作自测（--self-test-actions）", 420)
{
    Stage.Stage stage => app.Stage;
    TestWindow? fake;
    int shotIndex;
    readonly List<string> revealed = [];

    protected override void Prepare()
    {
        // 启动时默认团子穿的是哪套、设置里存的是哪套（上一次自测最后换成了别的，这次开出来应该还是它）
        launchStyle = stage.Actor(null)?.Style;
        savedStyle = app.Settings.DefaultPetStyle;
        // 这份自测不看新手介绍（另有 --self-test-onboarding）：先记成看过了，免得空副本上它自己弹出来
        app.Settings.Onboarded = true;
        app.SaveSettings();
        // 真的感官先停下（不存设置）：你几分钟没碰电脑、复制了东西，都不该打乱前面的检查；「感官」那节再一项项打开
        app.Sensors.StopAll();
        app.Links.StopAll();
        // 聊天框你几分钟不碰电脑会自己收起：自测时当你一直在（「离开电脑一阵」那项自己改）
        app.ChatIdleOverride = 0;
        // 你正在全屏看视频、玩游戏时，任务栏藏起来、桌宠都安静：先当作「不全屏」（「全屏免打扰」那节自己切换；系统真的状态另外看）
        stage.TestFullscreen = false;
        stage.CheckFullscreenNow();
        foreach (var f in Directory.GetFiles(outDir, "a*.png")) File.Delete(f);
    }

    protected override void Cleanup() => fake?.Dispose();

    // MARK: 工具

    ScreenInfo Main => app.Desk.Screens.FirstOrDefault(s => s.Primary) ?? app.Desk.Screens[0];
    double Px => Main.Scale;
    /// 地面高度（任务栏大小会变，每次现查）
    double FloorY => Main.Visible.MinY;
    bool OnFloor(PetActor a) => Math.Abs(a.Feet.Y - Screens.AtFeet(app.Desk.Screens, a.Feet).Floor) <= 1;
    /// 自测跑的时候你可能正好不在电脑前（离开的感官会让它去睡觉），每次摆姿势前告诉它你在
    IEnumerable<Pause> CheckAwayDuringReply(PetActor a)
    {
        string reply = a.LastSaid;
        r.Check("试说完成后气泡显示实际回复", reply.Contains("（假模型）收到") && a.BubbleText == reply);
        a.Force(PetMode.Idle);
        a.Handle(new PetEvent.UserAway());
        yield return Until(2, () => a.Mode == PetMode.Sleeping);
        r.Check("离开后照常入睡，晚安不盖掉试说回复", ok && a.BubbleText == reply);
        Here(a);
        a.Hush();
    }

    static void Here(PetActor a) => a.Handle(new PetEvent.UserBack());
    /// 测试窗口看得见的外框（桌面坐标，y 朝上）
    Box FakeFrame => Box.FromScreen(fake!.Visible);
    bool Said(PetActor a, string key, params (string, string)[] fill) => Text.Lines(key, fill).Contains(a.LastSaid);

    /// 把桌宠窗口（和测试窗口）按它们在屏幕上的位置拼成一张图。只截 Tufty 自己的窗口
    void Shot(string name, IEnumerable<PetActor> pets, bool withFake = false)
    {
        var parts = new List<(SKImage Img, Box Frame)>();
        if (withFake && fake != null && Native.IsWindowVisible(fake.Hwnd) != 0 && fake.Capture() is { } back) parts.Add((back, FakeFrame));
        foreach (var a in pets) if (a.Snapshot() is { } img) parts.Add((img, a.WindowFrame));
        if (parts.Count == 0) return;
        var box = parts.Select(p => p.Frame).Aggregate((x, y) => new Box(Math.Min(x.MinX, y.MinX), Math.Min(x.MinY, y.MinY), Math.Max(x.MaxX, y.MaxX), Math.Max(x.MaxY, y.MaxY)));
        double pad = 20 * Px;
        box = box.Inset(-pad, -pad);
        using var surface = SKSurface.Create(new SKImageInfo((int)Math.Ceiling(box.Width), (int)Math.Ceiling(box.Height)));
        var c = surface.Canvas;
        c.Clear(new SKColor(219, 227, 237));
        foreach (var (img, f) in parts)
            c.DrawImage(img, SKRect.Create((float)(f.MinX - box.MinX), (float)(box.MaxY - f.MaxY), (float)f.Width, (float)f.Height), new SKSamplingOptions(SKFilterMode.Linear));
        shotIndex++;
        using var png = surface.Snapshot().Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(outDir, $"a{shotIndex:00}-{name}.png"), png.ToArray());
        foreach (var p in parts) p.Img.Dispose();
    }

    // MARK: 步骤

    protected override IEnumerable<Pause> Script()
    {
        yield return Sleep(0.8);
        foreach (var s in app.Desk.Screens) r.Note(s.ToString());
        // 两只之间的那几节要两只：数据副本里只有一只（或者只有默认的团子）就再放一只默认的
        if (stage.Actors.Count < 2)
        {
            var extra = app.Store.ListPets().FirstOrDefault(p => stage.Actor(p.Id) == null);
            if (extra != null) stage.Add(extra.Id, extra.Name, app.Store.LoadAssets(extra)?.Head, extra.Style);
            else stage.Add(null, "二号", null, PetStyle.Hoodie);
            r.Note("数据副本里不到两只：自测临时又放了一只");
        }
        if (stage.Actors.Count == 0) { r.Check("数据副本里有桌宠在桌面上", false); yield break; }
        var a = stage.Actors[0];
        stage.RevealFileAction = revealed.Add;
        bool originalPlay = app.Settings.WindowPlay;
        if (!originalPlay) app.SetWindowPlay(true);
        stage.AutoHide = false;
        // 单宠落地和跳窗时，其他桌宠不能随机游走到落点触发问候，或抢先跳到同一扇窗口。
        // 下一节 Together 会重新布置两只桌宠并独立验证相遇、抢食和挨着睡。
        foreach (var p in stage.Actors.Skip(1))
        {
            p.Recall(new Vec(Main.Visible.MinX + 90 * Px, FloorY));
            p.Force(PetMode.Idle, 120);
        }

        foreach (var x in TaskbarGround(a)) yield return x;
        // 你正全屏玩游戏、看视频：主屏被盖住，测试窗口在下面（桌宠本来就不该站到被盖住的窗口上）。不把测试窗口弹到你的游戏上面，这几节跳过
        if (app.Desk.FullscreenScreen() is { } covered && covered == app.Desk.Screens.First(s => s.Primary).Frame)
        {
            r.Section("在窗口上玩");
            r.Note("主屏上有全屏的程序（游戏、视频）盖着：测试窗口会被挡住，这一节跳过（不把测试窗口弹到你的程序上面）。关掉全屏再跑一次就会测");
            if (!originalPlay) app.SetWindowPlay(false);
        }
        else foreach (var x in WindowPlay(a, originalPlay)) yield return x;
        foreach (var x in Together()) yield return x;
        foreach (var x in Links()) yield return x;
        foreach (var x in TrayAndHide()) yield return x;
        foreach (var x in ThemeMenu()) yield return x;
        foreach (var x in PanelSection()) yield return x;
        foreach (var x in PetsSection()) yield return x;
        foreach (var x in CreateSection()) yield return x;
        foreach (var x in SettingsSection()) yield return x;
        foreach (var x in MenuSection()) yield return x;
        foreach (var x in SensorSection()) yield return x;
        foreach (var x in PomodoroSection()) yield return x;
        foreach (var x in TypingSection()) yield return x;
        foreach (var x in CalendarSection()) yield return x;
        foreach (var x in ShareSection()) yield return x;
        foreach (var x in TagalongSection()) yield return x;
        foreach (var x in DangoSection()) yield return x;
        foreach (var x in LaunchSection()) yield return x;
        foreach (var x in VoiceSection()) yield return x;
        foreach (var x in DiagnosticsSection()) yield return x;
        foreach (var x in AuditSection()) yield return x;
    }

    /// W3.2 任务栏当地面：用你电脑上真的任务栏（只读位置，不去挪它）
    IEnumerable<Pause> TaskbarGround(PetActor a)
    {
        r.Section("任务栏当地面");
        var tb = Taskbar.Read();
        var raw = app.Desk.Screens.FirstOrDefault(s => s.Primary) ?? app.Desk.Screens[0];
        r.Note(tb is var (edge, rect, auto) ? $"任务栏在{edge switch { Taskbar.Edge.Bottom => "下面", Taskbar.Edge.Left => "左边", Taskbar.Edge.Right => "右边", _ => "上面" }}"
                                              + $"{(auto ? "，自动隐藏" : "")}，{rect}" : "读不到任务栏");
        a.Recall(new Vec(Main.Visible.MidX, FloorY + 200 * Px));
        Here(a);
        yield return Until(4, () => OnFloor(a) && a.Mode != PetMode.Falling);
        r.Check("落在地面上", ok, $"脚 {a.Feet} 地面 {FloorY}");
        if (tb is var (e, bar, hide))
        {
            if (e == Taskbar.Edge.Bottom && !hide)
                r.Check("任务栏在下面：站在任务栏顶上", Math.Abs(a.Feet.Y - bar.MaxY) < 1, $"脚 {a.Feet.Y} 任务栏顶 {bar.MaxY}");
            else if (hide)
                r.Check("任务栏自动隐藏：那条边让出 2 像素", Main.Visible != raw.Visible, $"可用 {raw.Visible} → {Main.Visible}");
            else
                r.Check("任务栏在旁边 / 上面：站在屏幕底边", Math.Abs(a.Feet.Y - raw.Frame.MinY) < 1, $"脚 {a.Feet.Y} 屏幕底 {raw.Frame.MinY}");
            if (e is Taskbar.Edge.Left or Taskbar.Edge.Right && !hide)
                r.Check("走不到任务栏上（脚离任务栏 40 点以上）", a.Feet.X - Main.Visible.MinX >= 40 * Px - 0.5 && Main.Visible.MaxX - a.Feet.X >= 40 * Px - 0.5);
        }
        r.Check("系统说「平常」时不算全屏（系统回答 5 = 平常）", NotificationState() != Native.QUNS_ACCEPTS_NOTIFICATIONS || app.Desk.FullscreenScreen() == null);
        r.Check("系统说「全屏」时算全屏", !Native.IsFullscreenState(NotificationState()) || app.Desk.FullscreenScreen() != null);
        r.Note($"系统说的现在的状态（5 = 平常，2/3/4 = 全屏、全屏游戏、演示）：{NotificationState()}；现在算不算全屏：{(app.Desk.FullscreenScreen() == null ? "不算" : "算")}");
    }

    static unsafe int NotificationState()
    {
        int st = 0;
        Native.SHQueryUserNotificationState(&st);
        return st;
    }

    IEnumerable<Pause> WindowPlay(PetActor a, bool originalPlay)
    {
        var vf = Main.Visible;
        double px = Px;
        r.Section("测试窗口");
        // 和 Mac 一样：离左下角 (260, 140)，520 × 260（点）
        int left = (int)(vf.MinX + 260 * px), bottom = (int)-(vf.MinY + 140 * px);
        fake = new TestWindow(new RECT(left, bottom - (int)(260 * px), left + (int)(520 * px), bottom));
        stage.TestPlatformWindows = [fake.Hwnd];
        nint id = fake.Hwnd;
        r.Check("没有抢焦点", Native.GetForegroundWindow() != id);
        yield return Until(2, () => stage.Platforms.Any(p => p.Window == id));
        r.Check("找到了测试窗口的顶边", ok, string.Join(" ", stage.Platforms));
        double Top() => FakeFrame.MaxY;

        r.Section("掉到窗口上");
        a.Recall(new Vec(FakeFrame.MidX, Top() + 260 * px));
        yield return Until(4, () => a.PerchWindow == id && a.Mode != PetMode.Falling);
        r.Check("落在窗口顶边上", ok && Math.Abs(a.Feet.Y - Top()) < 0.5, $"perch={a.PerchWindow} feet={a.Feet} top={Top()}");
        r.Check("舞台知道有桌宠站在窗口上（读得更勤）", stage.Actors.Any(x => x.IsPerched));

        r.Section("坐在窗口边上");
        Here(a); a.Force(PetMode.Sitting, 60);
        yield return Sleep(0.6);
        r.Check("坐着还在窗口上", a.Mode == PetMode.Sitting && a.PerchWindow == id);
        yield return Sleep(0.5);
        Shot("坐在边上晃腿", [a], true);
        var originalStyle = a.Style;
        foreach (var st in new[] { PetStyle.Hoodie, PetStyle.Cat, PetStyle.Mochi })
        {
            a.SetStyle(st);
            yield return Sleep(0.3);
        }
        a.SetStyle(originalStyle);
        r.Check("换造型时还在窗口上", a.PerchWindow == id && a.Style == originalStyle);
        Here(a); a.Force(PetMode.Lying, 60);
        yield return Sleep(1.2);
        Shot("在窗口上趴着", [a], true);
        r.Check("趴着还在窗口上", a.Mode == PetMode.Lying && a.PerchWindow == id);

        r.Section("窗口挪了跟着走");
        Here(a); a.Force(PetMode.Sitting, 60);
        var before = a.Feet;
        var v = fake.Visible;
        int dx = (int)(140 * px), dy = (int)(60 * px);
        fake.MoveTo(new RECT(v.Left + dx, v.Top - dy, v.Right + dx, v.Bottom - dy));
        yield return Until(2, () => Math.Abs(a.Feet.Y - Top()) < 0.5);
        r.Check("跟着窗口往右上挪", ok && Math.Abs(a.Feet.X - before.X - dx) < 1 && a.PerchWindow == id, $"前 {before} 后 {a.Feet}");
        v = fake.Visible;
        int down = (int)(90 * px);
        fake.MoveTo(new RECT(v.Left, v.Top + down, v.Right, v.Bottom + down));
        yield return Until(2, () => Math.Abs(a.Feet.Y - Top()) < 0.5);
        r.Check("窗口往下挪也跟着下去，不会掉", ok && a.PerchWindow == id && a.Mode == PetMode.Sitting);

        r.Section("走出边掉下来");
        Here(a); a.Force(PetMode.Walking, 30, FakeFrame.MaxX + 120 * px);
        var startX = a.Feet.X;
        yield return Until(10, () => a.PerchWindow == null && a.Mode == PetMode.Falling);
        r.Check("离开窗口右侧进入下落", ok && a.Feet.X > startX && a.Feet.X >= FakeFrame.MaxX,
            $"start={startX} feet={a.Feet} mode={a.Mode} window={FakeFrame}");
        yield return Until(15, () => a.PerchWindow == null && a.Mode != PetMode.Walking && a.Mode != PetMode.Falling);
        r.Check("走过头掉到地上，往前划了一道弧", ok && OnFloor(a) && a.Feet.X > FakeFrame.MaxX + 10 * px, $"feet={a.Feet} mode={a.Mode} 窗口 {FakeFrame}");

        r.Section("跳回窗口上");
        Here(a); a.Force(PetMode.Idle, 60);
        Here(a); a.Force(PetMode.Walking, 30, FakeFrame.MaxX - 40 * px);
        yield return Until(15, () => a.Mode != PetMode.Walking);
        Here(a); a.Force(PetMode.Idle, 60);
        bool jumped = a.JumpUp(stage.Platforms);
        r.Check("找到跳得上去的地方", jumped);
        yield return Until(4, () => a.PerchWindow == id && a.Mode != PetMode.Falling);
        r.Check("跳上去落在窗口上", ok, $"feet={a.Feet}");

        r.Section("在窗口上打滚、伸懒腰");
        if (stage.Platforms.FirstOrDefault(p => p.Window == id && p.Contains(a.Feet.X)) is { Window: not 0 } span)
        {
            Here(a); a.Force(PetMode.Rolling, 30, Math.Min(span.MaxX - 40 * px, Math.Max(span.MinX + 40 * px, a.Feet.X - 120 * px)));
            yield return Until(4, () => a.Mode != PetMode.Rolling);
            r.Check("打滚没滚下去", a.PerchWindow == id, $"feet={a.Feet}");
        }
        Here(a); a.Force(PetMode.Stretching, PetBrain.StretchLength);
        yield return Sleep(0.9);
        Shot("在窗口上伸懒腰", [a], true);
        yield return Until(3, () => a.Mode != PetMode.Stretching);
        r.Check("伸完懒腰回到发呆", ok && a.PerchWindow == id);

        r.Section("窗口关掉");
        Here(a); a.Force(PetMode.Sitting, 60);
        fake.Hide();
        yield return Until(4, () => a.PerchWindow == null && OnFloor(a) && a.Mode != PetMode.Falling);
        r.Check("掉到地上", ok, $"feet={a.Feet} mode={a.Mode}");

        r.Section("关掉「在窗口上玩」");
        fake.Restore();
        yield return Until(2, () => stage.Platforms.Any(p => p.Window == id));
        a.Recall(new Vec(FakeFrame.MidX, Top() + 200 * px));
        yield return Until(4, () => a.PerchWindow == id && a.Mode != PetMode.Falling);
        r.Check("又站到窗口上", ok);
        app.SetWindowPlay(false);
        r.Check("存进设置", !app.Store.LoadSettings().WindowPlay);
        yield return Until(4, () => a.PerchWindow == null && OnFloor(a) && a.Mode != PetMode.Falling);
        r.Check("关掉后掉下来，也不再找窗口", ok && stage.Platforms.Count == 0);
        a.Recall(new Vec(FakeFrame.MidX, Top() + 200 * px));
        yield return Until(4, () => a.Mode != PetMode.Falling && OnFloor(a));
        r.Check("关着时直接穿过窗口掉到地上", ok && a.PerchWindow == null && OnFloor(a));
        app.SetWindowPlay(originalPlay);
        r.Check("设置改回原样", app.Store.LoadSettings().WindowPlay == originalPlay);
        fake.Hide();
        stage.TestPlatformWindows = [];
    }

    /// first 先打招呼（带对方名字）、second 回应
    static bool Greeted(PetActor first, PetActor second) =>
        first.Personality.GreetLines(second.Name).Any(l => first.LastSaid.Contains(l) || l.Contains(first.LastSaid)) && second.Personality.ReplyLines().Any(l => second.LastSaid.Contains(l));

    /// 几只之间：碰到打招呼、抢一份食物、走过去挨着睡。用桌面上的头两只
    IEnumerable<Pause> Together()
    {
        r.Section("几只之间");
        PetActor a = stage.Actors[0], b = stage.Actors[1];
        foreach (var p in stage.Actors) p.Hush();   // 启动时的招呼是要紧的话、不让别的盖掉：先收住，看它们之间说的
        var vf = Main.Visible;
        double px = Px, mid = vf.MidX;
        Pause Settle() => Until(5, () => OnFloor(a) && OnFloor(b) && a.Mode != PetMode.Falling && b.Mode != PetMode.Falling);
        void Calm() { foreach (var p in new[] { a, b }) { Here(p); p.NoteInteraction(); p.Force(PetMode.Idle, 60); } }

        // 1. 碰到打招呼
        a.Recall(new Vec(mid - 150 * px, FloorY + 200 * px));
        b.Recall(new Vec(mid + 150 * px, FloorY + 200 * px));
        yield return Settle();
        Calm();
        stage.ForgetMeetings();
        b.Force(PetMode.Walking, 60, a.Feet.X + 30 * px);
        yield return Until(12, () => a.Mode == PetMode.Happy || b.Mode == PetMode.Happy);
        r.Check("走到同伴身边会打招呼", ok, $"a={a.Mode} b={b.Mode}");
        yield return Until(3, () => a.Mode == PetMode.Happy && b.Mode == PetMode.Happy);
        r.Check("对方也挥手回应", ok, $"a={a.Mode} {a.LastSaid} / b={b.Mode} {b.LastSaid}");
        r.Check("说的是打招呼的话（带名字或回应）",
                // 谁先开口看谁先「看见」对方（差一帧的事）：两种顺序都算
                Greeted(b, a) || Greeted(a, b),
                $"{b.Name}：{b.LastSaid} / {a.Name}：{a.LastSaid}");
        r.Check("面对面", (b.Feet.X - a.Feet.X) * a.Facing > 0 && (a.Feet.X - b.Feet.X) * b.Facing > 0, $"a 朝 {a.Facing} b 朝 {b.Facing}");
        yield return Sleep(0.4);
        Shot("碰到打招呼", [a, b]);

        // 2. 抢一份食物
        a.Recall(new Vec(mid - 260 * px, FloorY + 200 * px));
        b.Recall(new Vec(mid + 260 * px, FloorY + 200 * px));
        yield return Settle();
        Calm();
        stage.SpawnFood(new Vec(mid, FloorY + 120 * px));
        yield return Until(4, () => a.Mode == PetMode.Walking && b.Mode == PetMode.Walking);
        r.Check("两只都冲过去", ok, $"a={a.Mode} b={b.Mode}");
        yield return Until(10, () => stage.FoodCount == 0);
        r.Check("被吃掉了", ok);
        yield return Sleep(0.15);
        var (win, lose) = a.Mode == PetMode.Eating ? (a, b) : (b, a);
        r.Check("抢赢的得意", win.Personality.WinLines(lose.Name).Any(l => win.LastSaid.Contains(l)), $"{win.Name}：{win.LastSaid}");
        double gapBefore = Math.Abs(win.Feet.X - lose.Feet.X);
        yield return Until(3, () => lose.Personality.LostFoodLines(win.Name).Any(l => lose.LastSaid.Contains(l)));
        r.Check("没抢到的退开一步再嘟囔", ok && Math.Abs(win.Feet.X - lose.Feet.X) > gapBefore + 40 * px,
                $"{lose.Name}：{lose.LastSaid} 相距 {gapBefore:0} → {Math.Abs(win.Feet.X - lose.Feet.X):0}");
        Shot("抢食物", [a, b]);

        // 3. 一起睡
        a.Recall(new Vec(mid - 250 * px, FloorY + 200 * px));
        b.Recall(new Vec(mid + 150 * px, FloorY + 200 * px));
        yield return Settle();
        Calm();
        a.Force(PetMode.Sleeping, 60);
        b.Handle(new PetEvent.UserAway());
        yield return Until(15, () => b.IsSnuggling);
        r.Check("走过去挨着睡下", ok && b.Mode == PetMode.Sleeping, $"b={b.Mode} 说：{b.LastSaid}");
        double gap = Math.Abs(a.Feet.X - b.Feet.X);
        r.Check("挨得很近（身子稍微叠着）", gap < a.WindowFrame.Width * 0.45, $"相距 {gap:0}");
        yield return Sleep(1);
        Shot("挨着睡", [a, b]);
        foreach (var p in new[] { a, b }) Here(p);
        yield return Until(3, () => a.Mode != PetMode.Sleeping && b.Mode != PetMode.Sleeping);
        r.Check("你回来了一起醒", ok);
    }

    /// W3.3 托盘图标、隐藏全部、快捷键、开机启动、托盘菜单。不按键、不点菜单：直接调它们会调的那个方法
    IEnumerable<Pause> TrayAndHide()
    {
        r.Section("托盘和隐藏全部");
        r.Check("托盘图标放上了", app.Tray.IconShown);
        r.Check("测试副本不占全局快捷键（和 Mac 一样）", app.HideKey == null && !app.HotKeyTaken);
        r.Check("Win+Alt+H 在这台电脑上没被别的程序占（试一下马上放开）", TrayWindow.TryHotKey(WinHotKey.HidePetsDefault) == 0);
        // 托盘图标出图：深色、浅色任务栏，正常、隐藏时；16 到 32 像素
        using (var sheet = SKSurface.Create(new SKImageInfo(4 * 48 + 8, 4 * 48 + 8)))
        {
            var c = sheet.Canvas;
            c.Clear(SKColors.White);
            int col = 0;
            foreach (bool light in new[] { false, true })
                foreach (bool dim in new[] { false, true })
                {
                    using var bg = new SKPaint { Color = light ? new SKColor(0xF3, 0xF3, 0xF3) : new SKColor(0x20, 0x20, 0x20) };
                    c.DrawRect(col * 48 + 4, 4, 48, 4 * 48, bg);
                    int row = 0;
                    foreach (int px in new[] { 16, 20, 24, 32 })
                    {
                        using var img = TrayWindow.PawImage(px, light, dim);
                        c.DrawImage(img, col * 48 + 4 + (48 - px) / 2, 4 + row * 48 + (48 - px) / 2, new SKSamplingOptions(SKFilterMode.Nearest));
                        row++;
                    }
                    col++;
                }
            using var png = sheet.Snapshot().Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(outDir, "tray-icons.png"), png.ToArray());
        }

        // 全隐藏：快捷键按下去调的就是这个
        foreach (var p in stage.Actors) { Here(p); p.Force(PetMode.Idle, 30); }
        app.Tray.HotKeyPressed!();
        r.Check("隐藏全部：桌面上一只都不露", stage.IsConcealed && stage.Actors.All(p => !p.WindowVisible));
        r.Check("记进设置（下次启动也藏着）", app.Store.LoadSettings().PetsHidden);
        r.Check("托盘图标变淡，提示怎么叫出来", app.Tray.Dimmed && app.Tray.Tooltip == Text.One("menu.status.tooltip.hidden"), app.Tray.Tooltip);
        var menu = app.TrayMenu();
        TrayItem Item(TuftyApp.Cmd c) => menu.First(i => i.Id == (int)c);
        r.Check("菜单：「显示」可点、「隐藏」打勾", !Item(TuftyApp.Cmd.Show).Checked && Item(TuftyApp.Cmd.Hide).Checked);
        r.Check("菜单：藏着时不能投喂、叫回来，写明为什么",
                !Item(TuftyApp.Cmd.Feed).Enabled && !Item(TuftyApp.Cmd.RecallAll).Enabled && menu.Any(i => i.Text == Text.One("menu.status.hidden_note")));
        yield return Sleep(1);
        r.Check("藏着时不动（每帧不更新）", stage.Calm || stage.IsConcealed);
        app.Tray.HotKeyPressed!();
        yield return Sleep(0.3);
        r.Check("再按一次：全部出来", !stage.IsConcealed && stage.Actors.All(p => p.WindowVisible) && !app.Store.LoadSettings().PetsHidden);
        r.Check("托盘图标恢复", !app.Tray.Dimmed);
        r.Check("出来时有一只打招呼", stage.Actors.Any(p => Said(p, "app.say.revealed")), string.Join(" / ", stage.Actors.Select(p => p.LastSaid)));

        // 托盘菜单的几项
        app.Run(TuftyApp.Cmd.DockAll);
        // 走到屏幕边上再躲：宽屏上从中间走过去要二十来秒
        double far = stage.Actors.Max(p => Math.Min(p.Feet.X - Main.Visible.MinX, Main.Visible.MaxX - p.Feet.X));
        yield return Until(10 + far / (58 * Px), () => stage.Actors.All(p => p.Mode == PetMode.Docked));
        r.Check("全部躲到边上", ok, string.Join(" ", stage.Actors.Select(p => p.Mode)));
        r.Check("菜单里「全部躲到边上」打勾", app.TrayMenu().First(i => i.Id == (int)TuftyApp.Cmd.DockAll).Checked);
        app.Run(TuftyApp.Cmd.UndockAll);
        yield return Until(10, () => stage.Actors.All(p => p.Mode != PetMode.Docked && !p.IsHidden));
        r.Check("全部出来玩", ok, string.Join(" ", stage.Actors.Select(p => p.Mode)));
        bool auto = stage.AutoHide;
        app.Run(TuftyApp.Cmd.AutoHide);
        r.Check("「不用时自动躲到侧边」换了、存进设置", stage.AutoHide != auto && app.Store.LoadSettings().AutoHide != auto);
        app.Run(TuftyApp.Cmd.AutoHide);
        stage.AutoHide = false;
        var reaction = app.TrayMenu().Single(x => x.Text == Text.One("settings.links.title")).Sub!;
        int toggleId = TuftyApp.LinkBase + (int)PetLink.Pomodoro;
        bool wasEnabled = app.IsEnabled(PetLink.Pomodoro);
        r.Check("托盘联动菜单反映当前状态", reaction.Any(x => x.Id == toggleId && x.Checked == wasEnabled && x.Enabled));
        app.Run((TuftyApp.Cmd)toggleId);
        r.Check("托盘切换联动后保存且与设置一致", app.IsEnabled(PetLink.Pomodoro) != wasEnabled
            && app.Store.LoadSettings().LinkSwitches[Text.KeyOf(PetLink.Pomodoro)] != wasEnabled
            && app.SettingsStateNow().Links.Single(x => x.Id == Text.KeyOf(PetLink.Pomodoro)).IsOn != wasEnabled);
        app.Run((TuftyApp.Cmd)toggleId);
        bool login = app.Login.IsOn;
        app.Run(TuftyApp.Cmd.Login);
        r.Check("开机启动：打开（测试副本只记在内存里，不碰你电脑上的）", app.Login.IsOn != login && app.Login is MemoryLoginItem);
        app.Run(TuftyApp.Cmd.Login);
        r.Check("开机启动：关掉", app.Login.IsOn == login);
        yield return Sleep(0.1);

        // 仅向自己的测试托盘投递通知，覆盖窗口消息处理，不触发系统电源操作。
        foreach (int resume in new[] { Native.PBT_APMRESUMEAUTOMATIC, Native.PBT_APMRESUMESUSPEND })
        {
            Native.PostMessageW(app.Tray.Hwnd, Native.WM_POWERBROADCAST, Native.PBT_APMSUSPEND, 0);
            yield return Until(3, () => stage.SystemAsleep);
            r.Check($"托盘收到睡眠通知：舞台停下（{resume}）", ok);
            Native.PostMessageW(app.Tray.Hwnd, Native.WM_POWERBROADCAST, resume, 0);
            yield return Until(3, () => !stage.SystemAsleep);
            r.Check($"托盘收到唤醒通知：舞台恢复（{resume}）", ok && app.Tray.IconShown);
        }
    }

    /// 托盘菜单的「风格」（Mac 菜单栏 🐾 → 风格）：不弹真的菜单，直接调点了以后会调的那个方法
    IEnumerable<Pause> ThemeMenu()
    {
        r.Section("托盘菜单：风格");
        var menu = app.TrayMenu();
        var theme = menu.FirstOrDefault(i => i.Text == Text.One("ui.theme.menu.title"));
        r.Check("托盘菜单里有「风格」，在退出前面", theme?.Sub != null && menu.IndexOf(theme) < menu.FindIndex(i => i.Id == (int)TuftyApp.Cmd.Quit));
        if (theme?.Sub is not { } sub) yield break;
        r.Check("5 种风格按 Mac 的顺序", sub.Select(i => i.Id - TuftyApp.ThemeBase).SequenceEqual(Enumerable.Range(0, DPTheme.All.Count))
                                          && sub.Select(i => i.Text).SequenceEqual(DPTheme.All.Select(ThemeStore.MenuName)));
        r.Check("默认的那个标着（默认）", sub[0].Text == Text.One("ui.theme.menu.defaultName", ("名字", DPTheme.Default.Name)), sub[0].Text ?? "");
        r.Check("每种都有强调色小圆点、单选", sub.All(i => i.Swatch != null && i.Radio));
        // 真的搭一个系统菜单（不弹出来）读回去：子菜单、单选、小圆点都在
        var built = TrayWindow.Inspect(menu);
        File.WriteAllLines(Path.Combine(outDir, "tray-menu.txt"), built);
        int at = built.FindIndex(l => l.Contains(Text.One("ui.theme.menu.title")) && l.EndsWith(" 子菜单"));
        var subLines = at < 0 ? [] : built.Skip(at + 1).TakeWhile(l => l.StartsWith("  ")).ToList();
        r.Check("系统菜单里「风格」是个子菜单，5 项都是单选、带小圆点、只有一项打勾",
                subLines.Count == DPTheme.All.Count && subLines.All(l => l.Contains(" 单选") && l.Contains(" 圆点")) && subLines.Count(l => l.Contains(" 勾")) == 1,
                string.Join(" | ", subLines));
        string before = app.Settings.ThemeID;
        r.Check("现在用的那个打勾（只有一个）", sub.Count(i => i.Checked) == 1 && DPTheme.All[sub.First(i => i.Checked).Id - TuftyApp.ThemeBase].Id == ThemeStore.Shared.Theme.Id,
                ThemeStore.Shared.Theme.Id);
        // 小圆点出图：16 到 32 像素（菜单在 100%–200% 缩放下的大小）
        using (var sheet = SKSurface.Create(new SKImageInfo(DPTheme.All.Count * 40 + 8, 4 * 40 + 8)))
        {
            var c = sheet.Canvas;
            c.Clear(new SKColor(0xF9, 0xF9, 0xF9));
            for (int t = 0; t < DPTheme.All.Count; t++)
            {
                int row = 0;
                foreach (int px in new[] { 16, 20, 24, 32 })
                {
                    using var img = TrayWindow.SwatchImage(px, DPTheme.All[t].Accent.Light);
                    c.DrawImage(img, 4 + t * 40 + (40 - px) / 2, 4 + row * 40 + (40 - px) / 2, new SKSamplingOptions(SKFilterMode.Nearest));
                    row++;
                }
            }
            using var png = sheet.Snapshot().Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(outDir, "theme-swatches.png"), png.ToArray());
        }

        // 选一个别的
        int other = DPTheme.All.ToList().FindIndex(t => t.Id != ThemeStore.Shared.Theme.Id && t.Id != "mist");
        var pick = DPTheme.All[other];
        foreach (var p in stage.Actors) { Here(p); p.Force(PetMode.Idle, 30); }
        app.Run((TuftyApp.Cmd)(TuftyApp.ThemeBase + other));
        var saidRightAway = stage.Actors.Select(p => p.LastSaid).ToList();   // 马上记下（过一会儿两只碰面打招呼会盖掉）
        yield return Sleep(0.2);
        r.Check($"选「{pick.Name}」：界面的风格换了", ThemeStore.Shared.Theme.Id == pick.Id && DP.Theme.Id == pick.Id);
        r.Check("记进设置（下次启动还是它）", app.Store.LoadSettings().ThemeID == pick.Id);
        r.Check("有一只桌宠说「换成……风格啦」", saidRightAway.Any(x => x == Text.One("app.say.theme_changed", ("风格", pick.Name))),
                string.Join(" / ", stage.Actors.Select(p => p.LastSaid)));
        r.Check("菜单里改成它打勾", app.TrayMenu().First(i => i.Sub?.Any(x => x.Id == TuftyApp.ThemeBase) == true).Sub!.Single(i => i.Checked).Id == TuftyApp.ThemeBase + other);
        int saves = 0;
        void Count(DPTheme _) => saves++;
        ThemeStore.Shared.Changed += Count;
        app.Run((TuftyApp.Cmd)(TuftyApp.ThemeBase + other));
        ThemeStore.Shared.Changed -= Count;
        r.Check("再点打勾的那个：什么都不做", saves == 0);
        // 换回原来的
        app.Run((TuftyApp.Cmd)(TuftyApp.ThemeBase + DPTheme.All.ToList().FindIndex(t => t.Id == (DPTheme.All.Any(x => x.Id == before) ? before : DPTheme.Default.Id))));
        r.Check("换回原来的", app.Store.LoadSettings().ThemeID == (DPTheme.All.Any(x => x.Id == before) ? before : DPTheme.Default.Id));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern nint WindowFromPoint(POINT pt);

    // 只核对本程序的采样行是否被覆盖，不记录其他窗口信息。
    int PanelHits()
    {
        var area = app.Panel.PanelPixels;
        return new[] { 40 * Px, area.Width / 2, area.Width - 41 * Px }.Count(x =>
            WindowFromPoint(new POINT((int)(area.Left + x), (int)(area.Top + 8 * Px))) == app.Panel.Hwnd);
    }

    /// 托盘面板（左键）：和 Mac 菜单栏面板一样。只显示不抢焦点，按钮直接调面板自己的「点了什么」，面板自己画图（不截屏）
    IEnumerable<Pause> PanelSection()
    {
        r.Section("托盘面板");
        // 数据副本里放两只自测用的：一只在桌面上，一只收起来
        var one = Make("面板一号", new SKColor(0xE8, 0x9F, 0x71));
        var two = Make("面板二号", new SKColor(0x7F, 0xA8, 0xD8));
        app.PutOnDesk(one);
        var m = app.PanelModel;
        int changes = 0;
        m.Changed += () => changes++;
        var work = PanelWindow.PrimaryWork();
        int ax = work.Right - 120, ay = work.Bottom + 10;          // 托盘大概在的地方（任务栏在下面）
        nint before = Native.GetForegroundWindow();

        void Save(string name) => SavePng(app.Panel.Render(), $"panel-{name}");

        // 打开
        app.TrayClicked(ax, ay);
        yield return Sleep(0.4);
        r.Check("左键点托盘：面板出来了", app.Panel.IsShown && Native.IsWindowVisible(app.Panel.Hwnd) != 0);
        r.Check("不抢焦点（数据副本上只显示）", Native.GetForegroundWindow() == before || Native.GetForegroundWindow() != app.Panel.Hwnd);
        var px = app.Panel.PanelPixels;
        r.Check("在任务栏上面、不出屏幕", px.Bottom <= work.Bottom && px.Top >= work.Top && px.Left >= work.Left && px.Right <= work.Right, px.ToString());
        r.Check("在爪印附近（横着离得不远）", Math.Abs(px.Left + px.Width / 2 - ax) < px.Width / 2 + 10 * Px || px.Right >= work.Right - 9 * Px, $"{px} / {ax}");
        r.Check("宽 352 点（和 Mac 一样）", Math.Abs(px.Width - StickerPanelView.Width * Px) < 2, $"{px.Width} / {Px}");
        var infos = m.Pets;
        r.Check("面板里：桌面上的在前、收起来的在后", infos.Count == stage.Actors.Count + app.Store.ListPets().Count(p => stage.Actor(p.Id) == null)
                && infos.Take(stage.Actors.Count).All(i => i.Status != PetStatus.Stored) && infos.Skip(stage.Actors.Count).All(i => i.Status == PetStatus.Stored),
                string.Join(" / ", infos.Select(i => $"{i.Name}:{i.Status}")));
        r.Check("默认团子是默认的那只（不能收起）", infos.Where(i => i.Id == TuftyApp.DefaultPetID).All(i => i.IsDefault && !PanelModel.CanPutAway(i, infos)));
        r.Check("收起来的那只有头像", infos.First(i => i.Id == two.Id).Head != null);
        Save("open");

        // 每半秒刷新一次，看得见的没变就不重搭（先让大家站着别动：走动时第二行「散步」会变，那是真的变了）
        foreach (var still in stage.Actors) { Here(still); still.Force(PetMode.Idle, 30); }
        app.RefreshPanel();
        changes = 0;
        yield return Sleep(1.6);
        r.Check("开着时定时刷新，但没变的时候不整块重搭", changes <= 1, $"{changes} 次");

        // 选收起来的那只：放到桌面上
        m.Select(two.Id);
        r.Check("选收起来的：下面是「放到桌面上」", PanelModel.BodyFor(m.Selected, m.Concealed) == PanelModel.Body.Stored);
        yield return Sleep(0.2);
        Save("stored");
        m.Perform(new PetAction.PutOnDesk(two.Id));
        yield return Sleep(0.3);
        var a2 = stage.Actor(two.Id);
        r.Check("放到桌面上：面板保留，它来了，说「来啦」，记进设置", app.Panel.IsShown && a2 != null
                && a2.LastSaid == Text.One("app.say.put_on_desk", ("名字", two.Name)) && app.Store.LoadSettings().ActivePetIDs.Contains(two.Id));

        // 哄睡（面板留着看结果）。刚放上来的那只还在从上面掉下来（掉着的时候不睡，和 Mac 一样）：等它落地
        if (a2 != null) yield return Until(8, () => OnFloor(a2));
        app.ShowPanel(ax, ay, focus: false);
        m.Select(two.Id);
        if (a2 != null) { Here(a2); a2.Force(PetMode.Idle, 30); }
        m.Perform(new PetAction.ToggleSleep(two.Id));
        yield return Sleep(0.7);
        r.Check("哄睡：它睡了，面板还开着，变成「叫醒」", a2?.Mode == PetMode.Sleeping && app.Panel.IsShown && PanelModel.BodyFor(m.Selected, m.Concealed) == PanelModel.Body.ActionsSleeping);
        Save("sleeping");
        m.Perform(new PetAction.ToggleSleep(two.Id));
        yield return Sleep(0.3);
        r.Check("叫醒", a2?.Mode != PetMode.Sleeping);

        // 收起
        int onDesk = stage.Actors.Count;
        m.Perform(new PetAction.PutAway(two.Id));
        yield return Sleep(0.3);
        r.Check("收起：从桌面上拿下来，面板里变成收起来了，设置里也去掉了", stage.Actor(two.Id) == null && stage.Actors.Count == onDesk - 1
                && m.Pets.First(i => i.Id == two.Id).Status == PetStatus.Stored && !app.Store.LoadSettings().ActivePetIDs.Contains(two.Id));
        r.Check("收起时属性存下来了", app.Store.LoadStats(two.Id) != null);

        // 投喂
        int foods = stage.FoodCount;
        m.Perform(new PetAction.Feed(one.Id));
        yield return Sleep(0.2);
        r.Check("投喂：面板保持打开，掉下一份吃的", app.Panel.IsShown && stage.FoodCount == foods + 1);
        yield return Until(8, () => stage.FoodCount == 0);

        // 换风格：开着的面板跟着换
        yield return Sleep(0.2);
        var b1 = app.Panel.Render();
        string themeBefore = ThemeStore.Shared.Theme.Id;
        ThemeStore.Shared.Select(themeBefore == "candy" ? "matcha" : "candy");
        yield return Sleep(0.3);
        var b2 = app.Panel.Render();
        Save("theme");
        r.Check("换风格：开着的面板跟着换颜色", b1 != null && b2 != null && Differs(b1, b2));
        ThemeStore.Shared.Select(themeBefore);

        // 全部隐藏：保留面板，按钮灰掉
        m.Perform(new PetAction.ToggleConcealed());
        yield return Sleep(0.3);
        r.Check("隐藏全部：面板保留、桌宠都藏起来", app.Panel.IsShown && stage.IsConcealed);
        m.Select(one.Id);
        yield return Sleep(0.2);
        r.Check("藏着时：都是「隐藏中」，按钮灰掉", m.Pets.Where(i => i.Status != PetStatus.Stored).All(i => i.Status == PetStatus.Hidden)
                && PanelModel.BodyFor(m.Selected, m.Concealed) == PanelModel.Body.Concealed);
        Save("hidden");
        app.SetPetsHidden(false);

        // 新版面板：第二行写着在哪、默认团子用画出来的头像
        app.RefreshPanel();
        var oneInfo = m.Pets.FirstOrDefault(i => i.Id == one.Id);
        var places = new[] { "mainLeft", "mainCenter", "mainRight", "otherLeft", "otherCenter", "otherRight" }.Select(k => Text.One($"panel.sticker.{k}")).ToList();
        r.Check("面板第二行：桌面上的写着在哪块屏幕哪一边", oneInfo?.PanelLocation is { } loc && places.Any(loc.Contains), oneInfo?.PanelLocation ?? "（空）");
        r.Check("默认团子有头像（画出来的团子，不是爪印）", m.Pets.Where(i => i.IsDefault).All(i => i.Head != null));

        // 聊天：只打开输入框，不自己发消息
        app.ShowPanel(ax, ay, focus: false);
        m.Select(one.Id);
        var said = stage.Actor(one.Id)?.LastSaid;
        m.Perform(new PetAction.Chat(one.Id));
        yield return Sleep(0.4);
        r.Check("聊天：面板收起，打开和它聊天的输入框", !app.Panel.IsShown && app.ChatWin is { IsShown: true } && app.ChatPet == stage.Actor(one.Id));
        r.Check("聊天：只是打开，没有替用户发消息", stage.Actor(one.Id)?.LastSaid == said);
        app.CloseChat();

        // 轻玻璃：面板后面先垫一张 App 自己的测试壁纸（只截自己的窗口），再分别看玻璃和纯色回退
        app.ShowPanel(ax, ay, focus: false);
        yield return Sleep(0.3);
        var area = app.Panel.PanelPixels;
        app.Panel.Close();
        var wall = TestWallpaper(area);
        yield return Sleep(0.3);
        app.ShowPanel(ax, ay, focus: false);
        yield return Sleep(0.8);
        bool allowed = PanelWindow.GlassAllowed();
        r.Check(allowed ? "系统开着透明效果：用轻玻璃，玻璃垫在面板正下方" : "当前会话不支持玻璃：使用纯色",
                app.Panel.UsingGlass == allowed && (!allowed || Native.GetWindow(app.Panel.Hwnd, 2 /* 下一个 */) == app.Panel.GlassHwnd));
        var glassArea = app.Panel.PanelPixels;
        r.Note($"玻璃取样 {glassArea}，面板命中 {PanelHits()}/3");
        var shotGlass = ScreenShot.Capture(app.Panel.PanelPixels);
        SavePng(shotGlass, "panel-glass-screen");
        app.Panel.Close();
        r.Check("收起时玻璃也一起收起", app.Panel.GlassHwnd == 0 || Native.IsWindowVisible(app.Panel.GlassHwnd) == 0);
        app.Panel.ForceSolid = true;
        app.ShowPanel(ax, ay, focus: false);
        yield return Sleep(0.6);
        r.Check("纯色回退：没有玻璃那层", !app.Panel.UsingGlass && (app.Panel.GlassHwnd == 0 || Native.IsWindowVisible(app.Panel.GlassHwnd) == 0));
        r.Note($"强制纯色取样 {app.Panel.PanelPixels}，面板命中 {PanelHits()}/3");
        var shotSolid = ScreenShot.Capture(app.Panel.PanelPixels);
        SavePng(shotSolid, "panel-solid-screen");
        int ry = (int)(8 * Px), rx0 = (int)(40 * Px), rx1 = (int)(app.Panel.PanelPixels.Width - 40 * Px);
        int corners = ScreenShot.CornerDifference(shotGlass, shotSolid, Px);
        r.Check("玻璃面板四角没有方形底色", glassArea == app.Panel.PanelPixels && corners <= 5,
            $"四角最大通道差 {corners}/255");
        var gRow = ScreenShot.Row(shotGlass, ry, rx0, rx1);
        var sRow = ScreenShot.Row(shotSolid, ry, rx0, rx1);
        r.Note($"取样位置一致 {glassArea == app.Panel.PanelPixels}，玻璃起伏 {gRow.Spread:F2}，纯色起伏 {sRow.Spread:F2}");
        r.Check("纯色：面板顶上一整条颜色均匀（后面的壁纸透不过来）", sRow.Spread < 3, $"起伏 {sRow.Spread:0.0}");
        if (allowed)
            r.Check("玻璃：透出后面柔化过的壁纸（和纯色不一样、颜色有起伏）",
                    gRow.Spread > sRow.Spread + 2 && Math.Abs(gRow.Mean.R - sRow.Mean.R) + Math.Abs(gRow.Mean.G - sRow.Mean.G) + Math.Abs(gRow.Mean.B - sRow.Mean.B) > 12,
                    $"玻璃起伏 {gRow.Spread:0.0} 平均 {gRow.Mean} / 纯色 {sRow.Spread:0.0} {sRow.Mean}");
        else
            r.Check("系统回退：与强制纯色相同", gRow.Spread < 3 && gRow.Mean == sRow.Mean);
        app.Panel.ForceSolid = false;
        app.Panel.Close();
        wall.Close();

        // 再点一次爪印：收起
        app.ShowPanel(ax, ay, focus: false);
        yield return Sleep(0.2);
        app.TrayClicked(ax, ay);
        r.Check("再点一次爪印：收起", !app.Panel.IsShown);

        // 测试夹具会同时放入默认角色和照片。与真实新建一样，先让默认角色让位。
        foreach (var placeholder in stage.Actors.Where(p => p.PetID == null).ToArray()) stage.Remove(placeholder);
        var original = stage.Actors.Select(x => x.PetID ?? TuftyApp.DefaultPetID).ToHashSet();
        var third = Make("面板二号", SKColors.Teal);
        m.Perform(new PetAction.PutOnDesk(two.Id));
        app.SetFollower(stage.Actor(two.Id));
        var retained = stage.Actor(one.Id);
        app.ShowPanel(ax, ay, focus: false);
        var source = Native.MonitorFromWindow(app.Panel.Hwnd, Native.MONITOR_DEFAULTTONEAREST);
        var followerFeet = stage.Follower!.Feet;
        m.Perform(new PetAction.Recall(two.Id));
        r.Check("跟班不召回", stage.Follower?.PetID == two.Id && stage.Follower.Feet == followerFeet && app.Panel.IsShown);
        m.Perform(new PetAction.Recall(one.Id));
        r.Check("召回到面板所在屏幕", app.Panel.IsShown && retained != null && Screens.AtFeet(app.Desk.Screens, retained.Feet).Handle == source);
        foreach (var step in ContinuousPanel(one.Id, two.Id, source)) yield return step;
        app.Panel.Escape();
        r.Check("再次 Esc 关闭面板", !app.Panel.IsShown);
        app.PetsModel.Perform(new PetAction.Recall(one.Id, source));
        r.Check("详情召回不弹主面板", !app.Panel.IsShown && retained != null && Screens.AtFeet(app.Desk.Screens, retained.Feet).Handle == source);
        app.ShowPanel(ax, ay, focus: false);
        m.BeginSelection();
        m.Check(two.Id, false);
        app.RefreshPanel();
        r.Check("刷新保留草稿，不动桌面", m.Dirty && stage.Follower?.PetID == two.Id);
        app.Panel.Close();
        r.Check("关闭丢弃草稿", m.Draft == null && stage.Follower?.PetID == two.Id);
        var ac = original.Append(third.Id).ToHashSet();
        m.Perform(new PetAction.ApplyDesk(ac));
        r.Check("勾选保留原窗口、收起跟班、补齐新成员", stage.Actor(one.Id) == retained && stage.Actor(two.Id) == null
            && stage.Actor(third.Id) != null && stage.Follower == null);
        m.Perform(new PetAction.ApplyDesk(new HashSet<Guid> { one.Id, Guid.NewGuid() }));
        r.Check("无效目标整组拒绝", stage.Actor(third.Id) != null);
        int beforeFood = stage.FoodCount;
        m.Perform(new PetAction.Feed(two.Id));
        r.Check("失效投喂不转给别人", stage.FoodCount == beforeFood);
        app.PetsModel.Perform(new PetAction.UndoDesk());
        r.Check("详情撤销还原成员和跟班", stage.Follower?.PetID == two.Id && stage.Actor(third.Id) == null);
        m.Perform(new PetAction.UndoDesk());
        r.Check("撤销只能一次", stage.Follower?.PetID == two.Id && !app.PanelModel.CanUndo);
        m.Perform(new PetAction.ApplyDesk(new HashSet<Guid>()));
        m.Perform(new PetAction.PauseDesk(true));
        m.Perform(new PetAction.Recall(one.Id));
        r.Check("隐藏状态禁止召回", stage.IsConcealed && stage.Actors.All(p => p.IsConcealed));
        r.Check("空选及重复暂停保留名单", stage.IsConcealed && app.Store.LoadSettings().ActivePetIDs.Contains(two.Id));
        r.Check("撤销期限左闭右开，不受延迟派发影响", TuftyApp.WithinUndoWindow(TimeSpan.FromMilliseconds(4990))
            && !TuftyApp.WithinUndoWindow(TimeSpan.FromSeconds(5)) && !TuftyApp.WithinUndoWindow(TimeSpan.FromSeconds(6)));
        var hiddenIds = stage.Actors.Select(p => p.PetID).ToHashSet();
        var snapshot = app.TrayMenu();
        var choices = snapshot.SelectMany(t => t.Sub ?? []).Where(t => t.FollowerId != null).ToList();
        var checkedItem = choices.Single(t => t.Checked);
        var beforeRepeat = File.ReadAllBytes(Path.Combine(app.Store.Root, "settings.json"));
        var followerBefore = stage.Tagalong;
        app.ShowPanel(ax, ay, focus: false);
        app.RunTray(snapshot, (TuftyApp.Cmd)checkedItem.Id);
        m.Perform(new PetAction.SetFollower(two.Id));
        app.PerformSetting(new SettingsAction.SetTagalong(two.Id));
        r.Check("隐藏重选原跟班：三个入口不改组合、不关闭面板、不替换跟班",
            checkedItem.FollowerId == two.Id && stage.IsConcealed && app.Panel.IsShown && m.CanUndo
            && stage.Tagalong == followerBefore && hiddenIds.SetEquals(stage.Actors.Select(p => p.PetID))
            && File.ReadAllBytes(Path.Combine(app.Store.Root, "settings.json")).SequenceEqual(beforeRepeat));
        app.Panel.Close();
        app.RunTray(snapshot, (TuftyApp.Cmd)choices.Single(t => t.FollowerId == one.Id).Id);
        r.Check("隐藏切跟班只唤出目标", !stage.IsConcealed && stage.Actors.Count == 1 && stage.Follower?.PetID == one.Id && m.CanUndo);
        m.Perform(new PetAction.SetFollower(third.Id));
        app.PerformSetting(new SettingsAction.SetTagalong(Guid.NewGuid()));
        r.Check("失效跟班请求不解除、不消耗撤销", stage.Follower?.PetID == one.Id && m.CanUndo);
        m.Perform(new PetAction.UndoDesk());
        r.Check("一次撤销恢复全隐藏名单与跟班", stage.IsConcealed && stage.Follower?.PetID == two.Id
            && hiddenIds.SetEquals(stage.Actors.Select(p => p.PetID)) && !m.CanUndo);
        app.SetPetsHidden(false, say: false);
        r.Check("恢复显示不带出收起成员", stage.Actor(third.Id) == null && stage.Follower?.PetID == two.Id);
        m.Perform(new PetAction.PauseDesk(true));
        m.Perform(new PetAction.PutOnDesk(third.Id));
        r.Check("全隐藏放回单只只出现目标", !stage.IsConcealed && stage.Actors.Count == 1 && stage.Actor(third.Id) != null);
        m.Perform(new PetAction.UndoDesk());
        r.Check("撤销回到隐藏组合", stage.IsConcealed && stage.Follower?.PetID == two.Id && stage.Actor(third.Id) == null);
        var restoredDesk = app.Store.LoadSettings();
        r.Check("隐藏撤销同步保存成员及跟班", restoredDesk.PetsHidden && restoredDesk.TagalongOn
            && restoredDesk.TagalongID == two.Id && restoredDesk.ActivePetIDs.ToHashSet().SetEquals(
                stage.Actors.Select(actor => actor.PetID).OfType<Guid>()));
        m.Perform(new PetAction.ShowOnly(one.Id));
        r.Check("只显示目标并保存", !stage.IsConcealed && stage.Actors.Count == 1 && app.Store.LoadSettings().ActivePetIDs.SequenceEqual([one.Id]));
        // 不能把本帧前面多次同步读写的时间算进五秒。
        var expiryStart = System.Diagnostics.Stopwatch.StartNew();
        yield return Until(10, () => expiryStart.Elapsed.TotalSeconds >= 5.2);
        m.Perform(new PetAction.UndoDesk());
        r.Check("五秒后不得恢复", ok && !m.CanUndo && !stage.IsConcealed && stage.Actors.Count == 1, $"实际等待 {expiryStart.Elapsed.TotalSeconds:F3} 秒");
        m.Perform(new PetAction.PutOnDesk(third.Id));
        m.Perform(new PetAction.PutAway(third.Id));
        m.Perform(new PetAction.UndoDesk());
        r.Check("连续操作只撤销最后一次", stage.Actor(third.Id) != null && stage.Actor(one.Id) != null);
        m.Perform(new PetAction.PutAway(third.Id));
        app.DeletePet(third.Id, ask: false);
        m.Perform(new PetAction.UndoDesk());
        r.Check("删除使撤销失效", !m.CanUndo && stage.Actor(third.Id) == null);
        m.Perform(new PetAction.ApplyDesk(original));
        m.Perform(new PetAction.PutOnDesk(two.Id));
        app.SetFollower(stage.Actor(two.Id));
        m.Perform(new PetAction.UndoDesk());
        r.Check("外部变更使旧撤销失效", stage.Follower?.PetID == two.Id && !m.CanUndo);
        var oldMenu = app.TrayMenu();
        var oldItem = oldMenu.SelectMany(t => t.Sub ?? []).Single(t => t.FollowerId == two.Id);
        app.PerformSetting(new SettingsAction.SetTagalong(null));
        r.Check("明确解除跟班", stage.Follower == null);
        m.Perform(new PetAction.PutAway(two.Id));
        var replacement = Make(two.Name, SKColors.Blue);
        m.Perform(new PetAction.PutOnDesk(replacement.Id));
        app.SetFollower(stage.Actor(one.Id));
        app.RunTray(oldMenu, (TuftyApp.Cmd)oldItem.Id);
        r.Check("旧菜单目标已收起：同名替代者不得接手", stage.Follower?.PetID == one.Id);
        app.SetFollower(null);
        app.DeletePet(replacement.Id, ask: false);
        m.Perform(new PetAction.PutOnDesk(two.Id));

        // 删除（自测不问；数据副本直接删，不进回收站）
        app.DeletePet(two.Id, ask: false);
        app.DeletePet(one.Id, ask: false);
        r.Check("删除：档案没了，面板里也没了", app.Store.Profile(two.Id) == null && app.Store.Profile(one.Id) == null
                && app.PetInfos().All(i => i.Id != one.Id && i.Id != two.Id) && stage.Actor(one.Id) == null);
        r.Check("桌面上还有桌宠", stage.Actors.Count > 0);
    }

    /// 测试壁纸窗口：盖住面板要出现的地方（四周多出 60 点），花哨的壁纸 + 宽竖条，玻璃柔化后还看得出起伏
    System.Windows.Window TestWallpaper(System.Windows.Rect panelPx)
    {
        var g = new System.Windows.Controls.Grid();
        g.Children.Add(StickerPanelSheet.Wallpaper(DP.Dark));
        var bars = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Opacity = 0.55 };
        for (int i = 0; i < 12; i++)
            bars.Children.Add(new System.Windows.Controls.Border { Width = 70, Background = new System.Windows.Media.SolidColorBrush(i % 2 == 0 ? System.Windows.Media.Color.FromRgb(0x24, 0x4F, 0xA8) : System.Windows.Media.Color.FromRgb(0xFF, 0xC2, 0x4A)) });
        g.Children.Add(bars);
        var w = new System.Windows.Window
        {
            WindowStyle = System.Windows.WindowStyle.None, ResizeMode = System.Windows.ResizeMode.NoResize, ShowInTaskbar = false,
            Topmost = true, ShowActivated = false, Content = g, Width = 100, Height = 100, Title = "Tufty test wallpaper",
        };
        w.Show();
        var h = new System.Windows.Interop.WindowInteropHelper(w).Handle;
        int m = (int)(60 * Px);
        Native.SetWindowPos(h, -1, (int)panelPx.X - m, (int)panelPx.Y - m, (int)panelPx.Width + 2 * m, (int)panelPx.Height + 2 * m, 0x0010);
        return w;
    }

    static SKImage Face(SKColor c)
    {
        using var s = SKSurface.Create(new SKImageInfo(240, 300));
        s.Canvas.Clear(SKColors.Transparent);
        using var white = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var fill = new SKPaint { Color = c, IsAntialias = true };
        s.Canvas.DrawOval(120, 150, 116, 146, white);
        s.Canvas.DrawOval(120, 150, 104, 134, fill);
        return s.Snapshot();
    }

    /// 在数据副本里做一只自测用的（头像是个色块）
    PetProfile Make(string name, SKColor c)
    {
        using var head = Face(c);
        using var body = Face(c);
        return app.Store.CreatePet(name, PetStyle.Hoodie, new PetAssets(head, body, new Rgb(0.2, 0.2, 0.3), new Rgb(0.8, 0.6, 0.5), false), null, null);
    }

    void SavePng(System.Windows.Media.Imaging.BitmapSource? bmp, string name)
    {
        if (bmp == null) return;
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
        using var f = File.Create(Path.Combine(outDir, $"{name}.png"));
        enc.Save(f);
    }

    /// 「我的桌宠」窗口：从面板打开、改名、换性格、回卡片墙、放回桌面、删除、关了再开。只显示不抢焦点，按钮直接调页面自己的「点了什么」
    IEnumerable<Pause> PetsSection()
    {
        r.Section("我的桌宠");
        var one = Make("窗口一号", new SKColor(0xE8, 0x9F, 0x71));
        var two = Make("窗口二号", new SKColor(0x7F, 0xA8, 0xD8));
        app.PutOnDesk(one);
        var a1 = stage.Actor(one.Id)!;
        yield return Until(8, () => OnFloor(a1));
        var m = app.PetsModel;
        var page = app.PetsWin.Page;
        nint before = Native.GetForegroundWindow();

        // 从面板点头像进来
        var work = PanelWindow.PrimaryWork();
        app.ShowPanel(work.Right - 120, work.Bottom + 10, focus: false);
        app.PanelModel.Perform(new PetAction.ShowPets(one.Id));
        yield return Sleep(0.6);
        r.Check("面板上点头像：面板收起，「我的桌宠」打开在这只的详情", !app.Panel.IsShown && app.PetsWin.IsShown && m.OpenId == one.Id);
        r.Check("不抢焦点（数据副本上只显示）", Native.GetForegroundWindow() != app.PetsWin.Hwnd || before == app.PetsWin.Hwnd);
        SavePng(app.PetsWin.Render(), "pets-detail");
        r.Check("详情画出来了", app.PetsWin.Render() is { PixelWidth: > 1000 });

        // 改名：改的时候定时刷新不会把输入框冲掉
        page.BeginRename(one.Id);
        yield return Sleep(1.5);
        r.Check("改名中：每秒的刷新不打断输入框", page.IsEditing);
        foreach (var p in stage.Actors) Here(p);
        page.CommitName("  小橘子\n", m.Opened!);
        yield return Sleep(0.3);
        r.Check("改名：存进档案，桌面上那只也改了，说「以后叫我……」", app.Store.Profile(one.Id)?.Name == "小橘子" && a1.Name == "小橘子"
                && a1.LastSaid == Text.One("app.say.renamed", ("名字", "小橘子")) && !page.IsEditing,
                $"存档匹配={app.Store.Profile(one.Id)?.Name == "小橘子"} 桌面匹配={a1.Name == "小橘子"} 编辑中={page.IsEditing} 状态={a1.Mode}");
        r.Check("改名确认仍显示在气泡中", a1.BubbleText == Text.One("app.say.renamed", ("名字", "小橘子")));
        r.Check("刷新后详情里是新名字", m.Opened?.Name == "小橘子");
        page.BeginRename(one.Id);
        page.CommitName(" \n ", m.Opened!);
        r.Check("空名字：不改", app.Store.Profile(one.Id)?.Name == "小橘子" && !page.IsEditing);

        // 换性格
        m.Perform(new PetAction.SetPersonality(one.Id, PetPersonality.Tsundere));
        yield return Sleep(0.2);
        r.Check("换性格：存进档案，桌面上那只马上换，说一句示范台词", app.Store.Profile(one.Id)?.Temper == PetPersonality.Tsundere
                && a1.Personality == PetPersonality.Tsundere && a1.LastSaid == Text.One("personality.tsundere.sample") && m.Opened?.Personality == PetPersonality.Tsundere);
        SavePng(app.PetsWin.Render(), "pets-detail-renamed");

        // 回卡片墙
        m.Open(null);
        yield return Sleep(0.3);
        r.Check("回卡片墙：标题下面说几只、几只在桌面上", m.OpenId == null && m.Pets.Count == app.PetInfos().Count);
        SavePng(app.PetsWin.Render(), "pets-wall");

        // 收起来的那只：放回桌面（窗口留着）
        m.Open(two.Id);
        m.Perform(new PetAction.PutOnDesk(two.Id));
        yield return Sleep(1.3);
        r.Check("详情里点「放到桌面上」：它来了，窗口还开着，详情里变成在桌面上", stage.Actor(two.Id) != null && app.PetsWin.IsShown
                && m.Opened?.Id == two.Id && m.Opened.Status != PetStatus.Stored);

        // 删除正在看的：回卡片墙
        app.DeletePet(two.Id, ask: false);
        yield return Sleep(1.3);
        r.Check("删掉正在看的那只：回到卡片墙", m.OpenId == null && m.Pets.All(i => i.Id != two.Id));

        // 换风格：开着的窗口跟着换
        var b1 = app.PetsWin.Render();
        string themeBefore = ThemeStore.Shared.Theme.Id;
        ThemeStore.Shared.Select(themeBefore == "clay" ? "sakura" : "clay");
        yield return Sleep(0.3);
        var b2 = app.PetsWin.Render();
        SavePng(b2, "pets-wall-theme");
        r.Check("换风格：开着的窗口跟着换", b1 != null && b2 != null && Differs(b1, b2));
        ThemeStore.Shared.Select(themeBefore);

        // 关掉再开：还是同一个窗口，回到卡片墙
        nint h = app.PetsWin.Hwnd;
        app.PetsWin.Close();
        r.Check("关掉：窗口收起", !app.PetsWin.IsShown);
        app.ShowPets(null, focus: false);
        yield return Sleep(0.3);
        r.Check("再打开：还是那个窗口，卡片墙", app.PetsWin.IsShown && app.PetsWin.Hwnd == h && m.OpenId == null);
        app.PetsWin.Close();
        app.DeletePet(one.Id, ask: false);
    }

    /// 新建向导：从面板打开、真的抠图、修一笔、头部、起名选性格、完成后放上桌面；再重新修图、改头部框保存。
    /// 不点鼠标：按钮背后就是 CreateModel 的方法，直接调；窗口只显示不抢焦点
    IEnumerable<Pause> CreateSection()
    {
        r.Section("新建桌宠");
        if (photo == null || !File.Exists(photo))
        {
            r.Note("没给 --photo <照片>，跳过");
            yield break;
        }
        nint before = Native.GetForegroundWindow();
        var work = PanelWindow.PrimaryWork();
        app.ShowPanel(work.Right - 120, work.Bottom + 10, focus: false);
        app.PanelModel.Perform(new PetAction.NewPet());
        yield return Sleep(0.5);
        var w = app.CreateWin;
        r.Check("面板上点「新建」：面板收起，向导打开", !app.Panel.IsShown && w is { IsShown: true });
        if (w == null) yield break;
        var m = w.Model;
        r.Check("不抢焦点（数据副本上只显示）", Native.GetForegroundWindow() != w.Hwnd || before == w.Hwnd);
        r.Check("默认名字：桌宠 N（N = 第几只）", m.Name == PetStore.NextDefaultName(app.Store.ListPets().Select(p => p.Name).ToList()), m.Name);
        SavePng(w.Render(), "create-photo");

        // 读不了的「照片」：停在第一步，说清楚
        string bad = Path.Combine(outDir, "not-a-photo.jpg");
        File.WriteAllText(bad, "这不是照片");
        m.Load(bad);
        yield return Until(30, () => !m.Analyzing);
        r.Check("读不了的照片：停在第一步，显示原因", m.Step == CreateStep.Photo && m.Error != null && m.Editor == null, m.Error ?? "");

        // 真的照片：后台抠图，界面不卡（帧还在走）
        int frames = app.Frames;
        var t0 = DateTime.UtcNow;
        m.Load(photo);
        yield return Sleep(0.3);
        r.Check("抠图时显示「正在找人、找脸…」，桌宠照常动", m.Analyzing && app.Frames > frames);
        SavePng(w.Render(), "create-analyzing");
        yield return Until(60, () => !m.Analyzing);
        r.Check("抠好了：自动到「修图」", m.Step == CreateStep.TouchUp && m.Editor != null && m.Error == null, m.Error ?? "");
        r.Note($"抠图用了 {(DateTime.UtcNow - t0).TotalSeconds:0.0} 秒");
        if (m.Editor == null) { w.Close(); yield break; }
        r.Check("找到了脸", m.HasFace);
        yield return Until(10, () => m.PreviewImage != null);
        r.Check("修图预览出来了", m.PreviewImage != null);

        // 擦一笔（右下角的背景），撤销、重做
        double before1 = m.Remaining;
        m.Erase = true;
        m.StrokeBegan(new System.Windows.Point(0.9, 0.85));
        m.StrokeMoved(new System.Windows.Point(0.95, 0.95));
        m.StrokeEnded();
        yield return Sleep(0.2);
        r.Check("擦一笔：留下的少了一点，能撤销", m.Remaining <= before1 && m.CanUndo);
        SavePng(w.Render(), "create-touchup");
        m.Undo();
        r.Check("撤销：能重做", !m.CanUndo && m.CanRedo);
        m.Redo();
        r.Check("重做：又能撤销", m.CanUndo && !m.CanRedo);

        // 关窗口（标题栏的 ×）= 取消：做过东西先问；继续就还在
        w.CloseButton();
        yield return Sleep(0.2);
        r.Check("点关闭：先问「放弃吗」，窗口还在", m.ConfirmingCancel && w.IsShown);
        SavePng(w.Render(), "create-confirm");
        w.Page.KeepEditing();
        r.Check("点「继续」：接着做", !m.ConfirmingCancel && w.IsShown);

        // 头部
        m.Next();
        yield return Until(30, () => !m.Rendering);
        r.Check("头部：有头部框、头像预览、素材做好了", m.Step == CreateStep.Head && m.HeadBox != null && m.HeadImage != null && m.Assets != null);
        SavePng(w.Render(), "create-head");

        // 造型（Mac OutfitStep）：六张全身照在后台画好，选橘猫
        m.Next();
        yield return Until(30, () => !m.Rendering && m.Portraits.Count == BodyCatalog.All.Length);
        var shots = BodyCatalog.All.Select(t => m.Portraits.TryGetValue(t.Id, out var i) ? i : null).ToList();
        r.Check("造型：六种造型都有这张照片的全身照", m.Step == CreateStep.Outfit && shots.All(i => i != null) && shots.Distinct().Count() == shots.Count,
                string.Join("、", BodyCatalog.All.Where(t => !m.Portraits.TryGetValue(t.Id, out var i) || i == null).Select(t => t.Name)));
        m.Style = PetStyle.Cat;
        yield return Sleep(0.2);
        r.Check("造型：选了橘猫", m.Style == PetStyle.Cat && m.CanAdvance);
        SavePng(w.Render(), "create-outfit");

        // 名字和性格
        m.Next();
        yield return Sleep(0.2);
        m.Name = "  自测小诗 ";
        m.Personality = PetPersonality.Clingy;
        w.Page.Rebuild();
        yield return Sleep(0.2);
        r.Check("名字和性格", m.Step == CreateStep.Identity && m.CanAdvance);
        SavePng(w.Render(), "create-identity");
        int before2 = app.Store.ListPets().Count;
        app.SetPetsHidden(true);
        m.Next();
        yield return Until(30, () => app.CreateWin == null);
        var made = app.Store.ListPets().FirstOrDefault(p => p.Name == "自测小诗");
        r.Check("完成：存档（名字去掉空格）、窗口关了", made != null && app.Store.ListPets().Count == before2 + 1 && app.CreateWin == null);
        if (made == null) yield break;
        var na = stage.Actor(made.Id);
        r.Check("隐藏时新建只显示新成员", !stage.IsConcealed && stage.Actors.Count == 1 && na != null);
        r.Check("存了原图和修图记录、性格、抠图版本", app.Store.SourcePhotoPath(made.Id) != null && app.Store.LoadEdits(made.Id).Strokes.Count == 1
                && made.Temper == PetPersonality.Clingy && made.Algo == Tufty.Studio.PhotoCutter.Version && made.HasFace);
        r.Check("存的是选的造型（橘猫），桌面上也是", made.Style == PetStyle.Cat && stage.Actor(made.Id)?.Style == PetStyle.Cat, made.Style.RawValue);
        r.Check("新的那只到桌面上，说一句黏人的示范台词", na != null && na.LastSaid == Text.One("personality.clingy.sample"), na?.LastSaid ?? "");
        r.Check("界面里：能重新修图", app.PetInfos().FirstOrDefault(i => i.Id == made.Id)?.CanEditCutout == true);
        if (na != null) yield return Until(8, () => OnFloor(na));
        // 表情：后台在头图上找眼睛和嘴，做好了换上（Mac makeFace）
        if (na != null) yield return Until(30, () => app.FacesPending == 0 && na.FaceShown != null);
        r.Check("新的那只后台补上了表情图（会眨眼、张嘴）", ok && na?.Face != null, $"还在做 {app.FacesPending} 只");

        // 重新修图：读回原来的修改；没改就直接关
        app.PetsModel.Perform(new PetAction.EditCutout(made.Id));
        var e = app.CreateWin;
        r.Check("重新修图：只有「修图」「头部」两步", e is { IsShown: true } && e.Model.IsEditing && e.Model.Steps.Count == 2);
        if (e == null) yield break;
        yield return Until(60, () => !e.Model.Analyzing);
        r.Check("读回原来那一笔", e.Model.Editor?.Edits.Strokes.Count == 1 && e.Model.CanUndo);
        SavePng(e.Render(), "create-edit");
        e.Model.RequestCancel();
        yield return Sleep(0.2);
        r.Check("什么都没改：取消直接关，不问", app.CreateWin == null);

        // 再开：改头部框，保存
        app.PetsModel.Perform(new PetAction.EditCutout(made.Id));
        e = app.CreateWin!;
        yield return Until(60, () => !e.Model.Analyzing);
        e.Model.Next();
        var box = e.Model.HeadBox ?? new System.Windows.Rect(0.3, 0.1, 0.4, 0.3);
        e.Model.SetHeadBox(new System.Windows.Rect(box.X + 0.02, box.Y, box.Width * 0.9, box.Height * 0.9), final: true);
        yield return Until(30, () => !e.Model.Rendering);
        SavePng(e.Render(), "create-edit-head");
        foreach (var p in stage.Actors) Here(p);
        e.Model.Next();
        yield return Until(30, () => app.CreateWin == null);
        r.Check("保存：记下头部框，桌面上那只说「修好啦」", app.CreateWin == null && app.Store.LoadEdits(made.Id).HeadBox != null
                && stage.Actor(made.Id)?.LastSaid == Text.One("app.say.cutout_saved"), stage.Actor(made.Id)?.LastSaid ?? "");
        yield return Until(30, () => app.FacesPending == 0 && stage.Actor(made.Id)?.FaceShown != null);
        r.Check("修过的头也补上了表情图", ok && stage.Actor(made.Id)?.Face != null);
        // 装扮：照片头找得到眼睛，帽子、眼镜、围巾都戴得上（Mac AccessoryLayers）
        if (stage.Actor(made.Id) is { } dressed)
        {
            dressed.SetOutfit(new Outfit(HatKind.Beanie, GlassesKind.Round, NeckKind.Scarf));
            Here(dressed);
            yield return Until(3, () => dressed.OutfitShown is { Hat: HatKind.Beanie, Glasses: GlassesKind.Round, Neck: NeckKind.Scarf });
            r.Check("戴上毛线帽、圆框眼镜、围巾：都画出来了", ok, dressed.OutfitShown.Summary);
            Shot("装扮-全套", [dressed]);
            dressed.SetOutfit(new Outfit());
            yield return Until(3, () => dressed.OutfitShown.IsEmpty);
            r.Check("全部摘下：都不画了", ok);

            // 建好以后换造型、换装扮（Mac 详情页 6 格、右键「造型」「装扮」）
            var did = made.Id;
            var originalStyle = dressed.Style;
            var menu = app.PetMenu(dressed);
            var styleMenu = menu.FirstOrDefault(i => i.Text == Text.One("menu.pet.style", ("造型", BodyCatalog.Name(dressed.Style))));
            var outfitMenu = menu.FirstOrDefault(i => i.Text == Text.One("menu.outfit.title", ("装扮", new Outfit().Summary)));
            r.Check("右键菜单有「造型」（6 种）和「装扮」（帽子 / 眼镜 / 脖子）", styleMenu?.Sub?.Count == 6 && outfitMenu?.Sub?.Count == 3
                    && outfitMenu.Sub[1].Enabled);
            int cat = Array.FindIndex(BodyCatalog.All, t => t.Id == PetStyle.Cat);
            app.RunPet(dressed, (int)TuftyApp.PetCmd.StyleBase + cat);
            r.Check("右键换成猫猫：存档、桌面上的都换了", app.Store.Profile(did)?.Style == PetStyle.Cat && dressed.Style == PetStyle.Cat);
            app.RunPet(dressed, (int)TuftyApp.PetCmd.HatBase + 1 + Array.IndexOf(Enum.GetValues<HatKind>(), HatKind.Crown));
            Here(dressed);
            yield return Until(3, () => dressed.OutfitShown.Hat == HatKind.Crown);
            r.Check("右键戴皇冠：存档里记下、头上画出来、说了句话", ok && app.Store.Profile(did)?.Wearing.Hat == HatKind.Crown
                    && Text.Lines("app.say.outfit_changed").Contains(dressed.LastSaid), dressed.LastSaid ?? "");
            r.Check("戴了东西：右键「装扮」最后有「全部摘掉」", app.PetMenu(dressed).Any(i => i.Sub?.Any(x => x.Id == (int)TuftyApp.PetCmd.TakeOffAll) == true));
            Shot("右键换造型和装扮", [dressed]);
            app.RunPet(dressed, (int)TuftyApp.PetCmd.TakeOffAll);
            r.Check("右键「全部摘掉」：存档里也清空了", app.Store.Profile(did)?.Outfit == null && dressed.Outfit.IsEmpty);

            // 详情页：点造型格子、装扮小按钮（界面发的就是这两个操作）
            app.PetsModel.Perform(new PetAction.SetStyle(did, PetStyle.Paper));
            app.PetsModel.Perform(new PetAction.SetOutfit(did, new Outfit(HatKind.Party, GlassesKind.Heart, NeckKind.Bowtie)));
            var info = app.PetInfos().First(i => i.Id == did);
            r.Check("详情页换成纸片人、戴派对帽 + 爱心眼镜 + 领结：列表里也是新的", info.Style == PetStyle.Paper.RawValue
                    && info is { Hat: HatKind.Party, Glasses: GlassesKind.Heart, Neck: NeckKind.Bowtie, CanWearGlasses: true });
            var portraits = BodyCatalog.All.Select(t => app.PortraitOf(did, t.Id)).ToList();
            r.Check("6 种造型的全身照都画出来了", portraits.All(x => x is { Width: > 20, Height: > 20 }));
            r.Check("全身照记住了（再要一次是同一张）", ReferenceEquals(portraits[0], app.PortraitOf(did, BodyCatalog.All[0].Id)));
            app.ShowPets(did, focus: false);
            yield return Until(2, () => app.PetsWin.IsShown && app.PetsModel.OpenId == did);
            SavePng(app.PetsWin.Render(), "pets-detail-dressed");
            r.Check("详情页画出来了（全身照、6 格造型、装扮）", app.PetsWin.Render() is { PixelWidth: > 1000 });

            // 收起来以后：全身照照样戴眼镜（后台补找眼睛，找到了换一张）
            // 隐藏中新建只唤出这一只。先验证最后一只保护，再放上陪测角色。
            app.PetsModel.Perform(new PetAction.PutAway(did));
            r.Check("最后一只不得收起", stage.Actors.Count == 1 && stage.Actor(did) != null);
            var companion = Make("收起陪测", SKColors.Teal);
            app.PutOnDesk(companion);
            app.PetsModel.Perform(new PetAction.PutAway(did));
            r.Check("收起来了", stage.Actor(did) == null);
            var storedBefore = app.PortraitOf(did, PetStyle.Hoodie);
            yield return Until(60, () => app.FacesPending == 0);
            var storedAfter = app.PortraitOf(did, PetStyle.Hoodie);
            r.Check("收起来的那只戴着眼镜：找眼睛时先用头像，找到了换成全身照", storedBefore == null && storedAfter != null);
            yield return Sleep(0.3);
            SavePng(app.PetsWin.Render(), "pets-detail-stored-dressed");
            app.PetsModel.Perform(new PetAction.SetOutfit(did, new Outfit()));
            app.PetsModel.Perform(new PetAction.SetStyle(did, originalStyle));
            r.Check("收起来的也能换回原来的造型、摘掉装扮", app.Store.Profile(did) is { } back && back.Style == originalStyle && back.Outfit == null);
            app.PetsModel.Perform(new PetAction.PutOnDesk(did));
            yield return Until(5, () => stage.Actor(did) != null);
            app.DeletePet(companion.Id, ask: false);
            app.PetsWin.Close();
        }

        foreach (var pause in PhotoUpgradeSection(made.Id, photo, bad)) yield return pause;

        // 没有原图的老桌宠：不能重新修图
        var legacy = Make("老桌宠", new SKColor(0x90, 0xC0, 0x90));
        r.Check("无本机原图不升级", !app.QueueUpgrade(legacy));
        r.Check("没有原图的：不显示「调整抠图」，点了也不开", app.PetInfos().First(i => i.Id == legacy.Id).CanEditCutout == false);
        app.PetsModel.Perform(new PetAction.EditCutout(legacy.Id));
        r.Check("（不开向导）", app.CreateWin == null);
        app.DeletePet(legacy.Id, ask: false);
        app.DeletePet(made.Id, ask: false);
        File.Delete(bad);
    }

    /// 设置页（和 Mac 的 SelfTestSettings 对应）：从面板齿轮打开，每一项改了看真的生效、存盘，再改回来。
    /// 按钮背后就是 SettingsModel.Send，直接调；录快捷键直接把按键交给页面
    IEnumerable<Pause> SettingsSection()
    {
        r.Section("设置");
        var original = app.Settings.Copy();
        AppSettings Saved() => app.Store.LoadSettings();
        var m = app.SettingsModel;
        nint before = Native.GetForegroundWindow();
        var work = PanelWindow.PrimaryWork();
        app.ShowPanel(work.Right - 120, work.Bottom + 10, focus: false);
        app.PanelModel.Perform(new PetAction.Settings());
        yield return Sleep(0.6);
        var w = app.SettingsWin;
        r.Check("面板上点齿轮：面板收起，设置打开", !app.Panel.IsShown && w.IsShown);
        // 轨道按钮只在套用模板后出现。逻辑树不包含这些可被 UI Automation 读到的子控件。
        static IEnumerable<string> TrackNames(System.Windows.DependencyObject parent)
        {
            if (parent is System.Windows.Controls.Primitives.RepeatButton button)
                yield return System.Windows.Automation.AutomationProperties.GetName(button);
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
                foreach (var name in TrackNames(System.Windows.Media.VisualTreeHelper.GetChild(parent, i)))
                    yield return name;
        }
        var trackNames = TrackNames(w.Page.View).ToHashSet();
        r.Check("设置滚动条与滑块的轨道操作有读屏名称",
            new[] { "pageUp", "pageDown", "decrease", "increase" }.All(key => trackNames.Contains(Text.One("win.ui." + key))));
        r.Check("不抢焦点（数据副本上只显示）", Native.GetForegroundWindow() != w.Hwnd || before == w.Hwnd);
        var st = m.State;
        r.Check("显示的是现在的设置", st.ThemeID == ThemeStore.Shared.Theme.Id && st.PetScale == original.PetScale && st.AutoHide == original.AutoHide
                && st.WindowPlay == original.WindowPlay && st.Reminders == original.Reminders && st.Language == original.Language);
        r.Check("每种电脑联动一行（这台用不上的不列）；有感官的能开关，其余只能演示", st.Links.Count == Enum.GetValues<PetLink>().Length - app.Links.Unavailable.Count
                && st.Links.All(l => l.Name.Length > 0 && l.Ready == app.ReadyLinks.Any(x => Text.KeyOf(x) == l.Id)));
        r.Check("离开时睡觉、深夜催睡两行", st.Sensors.Select(x => x.Id).SequenceEqual(["idle", "lateNight"]) && st.Sensors.All(x => x.Name.Length > 0 && x.Detail.Length > 0));
        r.Check("数据文件夹是这份副本", st.DataPath.Replace("%LOCALAPPDATA%", Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)) == app.Store.Root, st.DataPath);
        r.Check("测试副本：说明不注册全局快捷键", st.HotKeyState == HotKeyState.Unavailable && st.HotKeyDetail == Text.One("app.settings.hot_key.test_copy"), st.HotKeyDetail);
        r.Check("开机启动的状态和系统一致", (st.Login == LoginState.On) == app.Login.IsOn);
        r.Check("托盘菜单里也有「设置…」", app.TrayMenu().Any(i => i.Id == (int)TuftyApp.Cmd.Settings));
        SavePng(w.Render(), "settings");
        nint h = w.Hwnd;
        app.Run(TuftyApp.Cmd.Settings);
        r.Check("再打开还是同一个窗口", w.IsShown && w.Hwnd == h);

        // 风格
        var shot1 = w.Render();
        string other = DPTheme.All.First(t => t.Id != ThemeStore.Shared.Theme.Id).Id;
        m.Send(new SettingsAction.SetTheme(other));
        yield return Sleep(0.3);
        r.Check("换了风格，存下来了", ThemeStore.Shared.Theme.Id == other && m.State.ThemeID == other && Saved().ThemeID == other);
        var shot2 = w.Render();
        SavePng(shot2, "settings-theme");
        r.Check("设置窗口跟着换", shot1 != null && shot2 != null && Differs(shot1, shot2));
        m.Send(new SettingsAction.SetTheme(original.ThemeID));
        r.Check("换回来", Saved().ThemeID == original.ThemeID);

        // 大小
        var actors = stage.Actors.ToList();
        foreach (var p in actors) Here(p);
        m.Send(new SettingsAction.SetPetScale(1.3, false));
        yield return Sleep(0.3);
        r.Check("拖滑块：桌面上的桌宠马上变大", actors.All(p => Math.Abs(p.Scale - 1.3) < 1e-6), string.Join(",", actors.Select(p => p.Scale)));
        r.Check("还没松手：先不存", Saved().PetScale == original.PetScale);
        m.Send(new SettingsAction.SetPetScale(1.3, true));
        r.Check("松手：存下来了，说一句", Saved().PetScale == 1.3 && actors.Any(p => p.LastSaid == Text.One("app.say.scale.bigger")));
        m.Send(new SettingsAction.SetPetScale(2.0, true));
        r.Check("超出范围：夹到最大", m.State.PetScale == PetSize.Max && Saved().PetScale == PetSize.Max);
        m.Send(new SettingsAction.SetPetScale(0.72, true));
        yield return Sleep(0.2);
        r.Check("对齐到 5%：0.72 → 0.7", Saved().PetScale == 0.7 && actors.All(p => Math.Abs(p.Scale - 0.7) < 1e-6));
        r.Check("标签：小一点 · 70%", PetSize.Label(m.State.PetScale) == "小一点 · 70%", PetSize.Label(m.State.PetScale));
        m.Send(new SettingsAction.SetPetScale(original.PetScale, true));
        r.Check("恢复", Saved().PetScale == original.PetScale && actors.All(p => Math.Abs(p.Scale - original.PetScale) < 1e-6));

        // 行为
        m.Send(new SettingsAction.SetAutoHide(!original.AutoHide));
        r.Check("自动躲边：改了", stage.AutoHide == !original.AutoHide && Saved().AutoHide == !original.AutoHide);
        m.Send(new SettingsAction.SetAutoHide(original.AutoHide));
        r.Check("自动躲边：改回来", stage.AutoHide == original.AutoHide && Saved().AutoHide == original.AutoHide);
        m.Send(new SettingsAction.SetWindowPlay(!original.WindowPlay));
        r.Check("在窗口上玩：改了", stage.WindowPlay == !original.WindowPlay && Saved().WindowPlay == !original.WindowPlay);
        m.Send(new SettingsAction.SetWindowPlay(original.WindowPlay));
        r.Check("在窗口上玩：改回来", stage.WindowPlay == original.WindowPlay && Saved().WindowPlay == original.WindowPlay);
        m.Send(new SettingsAction.SetReminders(ReminderFrequency.More));
        r.Check("提醒多一点：舞台知道、存下来了", stage.Reminders == ReminderFrequency.More && Saved().Reminders == ReminderFrequency.More);
        r.Check("说明跟着变", m.State.Reminders.Detail().Contains("8 分钟"), m.State.Reminders.Detail());
        m.Send(new SettingsAction.SetReminders(original.Reminders));
        r.Check("提醒改回来", Saved().Reminders == original.Reminders && stage.Reminders == original.Reminders);

        // 电脑联动
        bool wasHeat = app.IsEnabled(PetLink.Heat);
        m.Send(new SettingsAction.SetLink("heat", !wasHeat));
        r.Check("「电脑热」开关存下来了", app.IsEnabled(PetLink.Heat) == !wasHeat && Saved().LinkSwitches["heat"] == !wasHeat);
        m.Send(new SettingsAction.SetLink("heat", wasHeat));
        m.Send(new SettingsAction.SetLink("nope", false));
        r.Check("改回来；不认识的开关按了不算", app.IsEnabled(PetLink.Heat) == wasHeat && !Saved().LinkSwitches.ContainsKey("nope"));
        // 碰过的开关会明确记下（和 Mac 一样）；测试完放回没碰过的样子
        app.Settings.LinkSwitches.Clear();
        foreach (var kv in original.LinkSwitches) app.Settings.LinkSwitches[kv.Key] = kv.Value;
        app.SaveSettings();
        yield return Until(5, () => stage.Pending == 0);
        // 设定可拿道具的姿势。自动趴下、睡眠、打滚都会按设计隐藏道具。
        foreach (var p in stage.Actors) { Here(p); p.NoteInteraction(); p.Force(PetMode.Sitting, 15); }
        stage.ResetLinkCooldowns();
        m.Send(new SettingsAction.DemoLink("heat"));
        yield return Until(3, () => stage.Actors.Any(p => p.Prop is Prop.Fan));
        r.Check("点「演示」：有桌宠拿起扇子", ok || stage.IsConcealed);
        if (!stage.IsConcealed)
        {
            yield return Until(3, () => stage.Actors.Any(p => p.PropShown is Prop.Fan));
            r.Check("扇子画出来了（拿在手上）", ok,
                string.Join(", ", stage.Actors.Select(p => $"{p.Mode}/{p.Prop}/{p.PropShown}")));
            Shot("道具-扇子", [.. stage.Actors.Where(p => p.Prop is Prop.Fan)]);
            if (stage.Actors.FirstOrDefault(p => p.PropShown is Prop.Fan) is { } holding)
            {
                holding.Force(PetMode.Lying, 15);
                yield return Until(1, () => holding.PropShown == null);
                r.Check("趴下时扇子隐藏，联动仍在", ok && holding.Prop is Prop.Fan);
                holding.Force(PetMode.Sitting, 15);
                yield return Until(1, () => holding.PropShown is Prop.Fan);
                r.Check("坐回去重新显示扇子", ok);
            }
        }
        yield return Until(10, () => stage.Actors.All(p => p.Prop == null));
        m.Send(new SettingsAction.SetQuietInFullscreen(!original.QuietInFullscreen));
        r.Check("全屏时安静：改了", stage.QuietInFullscreen == !original.QuietInFullscreen && Saved().QuietInFullscreen == !original.QuietInFullscreen);
        m.Send(new SettingsAction.SetQuietInFullscreen(original.QuietInFullscreen));
        r.Check("全屏时安静：改回来", stage.QuietInFullscreen == original.QuietInFullscreen && Saved().QuietInFullscreen == original.QuietInFullscreen);

        // 快捷键：录新的（按键直接交给页面，不发系统按键）
        var page = w.Page;
        m.StartRecording();
        r.Check("开始录：先放开旧的", m.Recording && app.HotKeyPaused);
        page.HandleKey(System.Windows.Input.Key.C, System.Windows.Input.ModifierKeys.Control, down: true);
        r.Check("Ctrl+C 不行，说明原因", m.Recording && m.RecordProblem?.Contains("Ctrl+C") == true, m.RecordProblem ?? "");
        page.HandleKey(System.Windows.Input.Key.P, System.Windows.Input.ModifierKeys.None, down: true);
        r.Check("不带修饰键不行", m.Recording && m.RecordProblem == Text.One("win.hotKey.problem.noModifier"));
        page.HandleKey(System.Windows.Input.Key.LeftCtrl, System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift, down: true);
        r.Check("按住的修饰键显示出来", m.HeldModifiers.SequenceEqual(["Ctrl", "Shift"]));
        w.Page.ScrollToBottom();
        SavePng(w.Render(), "settings-recording");
        page.HandleKey(System.Windows.Input.Key.Escape, System.Windows.Input.ModifierKeys.None, down: true);
        r.Check("Esc 取消：什么都没改", !m.Recording && !app.HotKeyPaused && Saved().HideHotKey == original.HideHotKey);
        m.StartRecording();
        page.HandleKey(System.Windows.Input.Key.J, System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift, down: true);
        var newKey = new HotKeySpec(38, "J", Control: true, Shift: true);
        r.Check("Ctrl+Shift+J 可以：存下来了（Mac 的按键编号）", !m.Recording && !app.HotKeyPaused && Saved().HideHotKey == newKey && Saved().HideHotKeyOn);
        r.Check("设置页显示新的键帽", WinHotKey.Caps(m.State.HotKey).SequenceEqual(["Ctrl", "Shift", "J"]));
        m.Send(new SettingsAction.ResetHotKey());
        r.Check("恢复默认：存的是 Mac 的默认值，这边显示 Win+Alt+H", Saved().HideHotKey == HotKeySpec.HidePetsDefault && m.State.HotKey == WinHotKey.HidePetsDefault);
        m.Send(new SettingsAction.SetHotKeyOn(false));
        r.Check("关掉快捷键", !Saved().HideHotKeyOn && m.State.HotKeyState == HotKeyState.Off && app.HideKey == null);
        r.Check("关掉时说明怎么藏", m.State.HotKeyDetail.Contains("托盘"), m.State.HotKeyDetail);
        m.Send(new SettingsAction.SetHotKeyOn(true));
        m.StartRecording();
        w.Close();
        r.Check("录到一半关窗口：放回原来的，不会卡在录制里", !m.Recording && !app.HotKeyPaused && Saved().HideHotKeyOn && !w.IsShown);
        app.ShowSettings(focus: false);
        yield return Sleep(0.3);
        r.Check("关了再开：还是那个窗口", w.IsShown && w.Hwnd == h);

        // 通用
        bool loginWas = app.Login.IsOn;
        m.Send(new SettingsAction.SetLoginItem(!loginWas));
        r.Check("开机启动：改了（测试副本只记在内存里），菜单也跟着", app.Login.IsOn == !loginWas
                && app.TrayMenu().First(i => i.Id == (int)TuftyApp.Cmd.Login).Checked == !loginWas && (m.State.Login == LoginState.On) == !loginWas);
        m.Send(new SettingsAction.SetLoginItem(loginWas));
        string other2 = Text.Language == "en" ? "ko" : "en";
        m.Send(new SettingsAction.SetLanguage(other2));
        yield return Sleep(0.2);
        r.Check("换语言：存下来了，提示重开", Saved().Language == other2 && m.State.LanguageNeedsRelaunch && !app.RelaunchRequested);
        w.Page.ScrollToBottom();
        SavePng(w.Render(), "settings-language");
        m.Send(new SettingsAction.SetLanguage(original.Language));
        // 自测强制中文，但 CI 的系统语言可能是英文。验证显式切回当前语言，再恢复原来的跟随系统选项。
        bool expected = Text.Resolve(original.Language, m.State.SystemLanguage) != Text.Language;
        r.Check("还原语言设置：重开提示符合系统语言", Saved().Language == original.Language && m.State.LanguageNeedsRelaunch == expected);
        m.Send(new SettingsAction.SetLanguage(Text.Language));
        r.Check("换回正在使用的语言：不用重开", Saved().Language == Text.Language && !m.State.LanguageNeedsRelaunch);
        m.Send(new SettingsAction.SetLanguage(original.Language));
        var now = (System.Text.Json.Nodes.JsonObject)Saved().ToJson();
        var was = (System.Text.Json.Nodes.JsonObject)original.ToJson();
        var diff = now.Select(kv => kv.Key).Union(was.Select(kv => kv.Key))
            .Where(k => k != "today" && now[k]?.ToJsonString() != was[k]?.ToJsonString()).ToList();
        r.Check("全部改回原样", diff.Count == 0, string.Join("; ", diff.Select(k => $"{k}: {was[k]?.ToJsonString()} → {now[k]?.ToJsonString()}")));
        w.Close();
    }

    /// 托盘菜单、右键菜单（和 Mac 的一样多）、拖文件给它吃。菜单不真的弹，直接看菜单项、执行菜单项
    IEnumerable<Pause> MenuSection()
    {
        r.Section("菜单和吃文件");
        var m1 = Make("菜单一号", new SKColor(0xE8, 0x9F, 0x71));
        Make("菜单二号", new SKColor(0x7F, 0xA8, 0xD8));                  // 收着的
        app.PutOnDesk(m1);
        yield return Until(8, () => stage.Actor(m1.Id) is { } x && OnFloor(x));
        var tray = app.TrayMenu();
        r.Check("托盘菜单：每只一行状态（名字 · 饱食度 · 心情）", stage.Actors.All(a => tray.Any(i => i.Text?.StartsWith(a.Name + " · ") == true && !i.Enabled)));
        r.Check("托盘菜单：我的桌宠、新建、桌面上的桌宠、新手介绍、关于", new[] { TuftyApp.Cmd.MyPets, TuftyApp.Cmd.NewPet, TuftyApp.Cmd.Onboarding, TuftyApp.Cmd.About }
                .All(c => tray.Any(i => i.Id == (int)c)) && tray.Any(i => i.Text == Text.One("menu.status.on_desk") && i.Sub != null));

        // 「桌面上的桌宠」：放上去、收起来
        var pets = app.Store.ListPets();
        var stored = pets.FirstOrDefault(p => stage.Actor(p.Id) == null);
        if (stored != null)
        {
            var sub = app.TrayMenu().First(i => i.Sub != null && i.Text == Text.One("menu.status.on_desk")).Sub!;
            int idx = pets.FindIndex(p => p.Id == stored.Id);
            r.Check("收起来的那只没打勾", !sub[idx].Checked);
            app.Run((TuftyApp.Cmd)(TuftyApp.OnDeskBase + idx));
            yield return Sleep(0.3);
            r.Check("点一下：放到桌面上", stage.Actor(stored.Id) != null);
            sub = app.TrayMenu().First(i => i.Sub != null && i.Text == Text.One("menu.status.on_desk")).Sub!;
            r.Check("打上勾了", sub[pets.FindIndex(p => p.Id == stored.Id)].Checked);
            app.Run((TuftyApp.Cmd)(TuftyApp.OnDeskBase + pets.FindIndex(p => p.Id == stored.Id)));
            yield return Sleep(0.3);
            r.Check("再点：收起来", stage.Actor(stored.Id) == null && !app.Store.LoadSettings().ActivePetIDs.Contains(stored.Id));
        }
        else r.Note("没有收起来的桌宠，跳过「桌面上的桌宠」");

        // 右键某一只
        var a = stage.Actor(m1.Id)!;
        var menu = app.PetMenu(a);
        r.Check("右键菜单：状态、详情、性格、喂、醒着 / 睡觉、出来玩 / 躲边、叫回来、隐藏、收起、删除、新建",
            menu[0].Text?.StartsWith(a.Name) == true
            && new[] { TuftyApp.PetCmd.Detail, TuftyApp.PetCmd.Feed, TuftyApp.PetCmd.Awake, TuftyApp.PetCmd.Sleep, TuftyApp.PetCmd.Undock, TuftyApp.PetCmd.Dock,
                       TuftyApp.PetCmd.Recall, TuftyApp.PetCmd.PutAway, TuftyApp.PetCmd.Delete, TuftyApp.PetCmd.NewPet }.All(c => menu.Any(i => i.Id == (int)c))
            && menu.Any(i => i.Sub?.Count == Enum.GetValues<PetPersonality>().Length));
        var other = Enum.GetValues<PetPersonality>().First(t => t != a.Personality);
        var was = a.Personality;
        app.RunPet(a, (int)TuftyApp.PetCmd.PersonalityBase + (int)other);
        r.Check("性格子菜单：换了、存了，打勾跟着换", a.Personality == other && app.Store.Profile(a.PetID!.Value)?.Temper == other
                && app.PetMenu(a).First(i => i.Sub?.Any(x => x.Id == (int)TuftyApp.PetCmd.PersonalityBase) == true).Sub!.Single(i => i.Checked).Id == (int)TuftyApp.PetCmd.PersonalityBase + (int)other);
        app.RunPet(a, (int)TuftyApp.PetCmd.PersonalityBase + (int)was);
        app.RunPet(a, (int)TuftyApp.PetCmd.Detail);
        yield return Sleep(0.4);
        r.Check("「详情…」打开我的桌宠，就是这一只", app.PetsWin.IsShown && app.PetsModel.OpenId == a.PetID);
        app.PetsWin.Close();
        var dango = stage.Actor(null);
        r.Check("默认团子：没有性格、装扮、收起、删除", dango == null || app.PetMenu(dango).All(i => i.Sub?.Any(x => x.Id >= (int)TuftyApp.PetCmd.PersonalityBase && x.Id < (int)TuftyApp.PetCmd.StyleBase) != true
                && i.Sub?.Any(x => x.Sub != null) != true && i.Id != (int)TuftyApp.PetCmd.Delete && i.Id != (int)TuftyApp.PetCmd.PutAway));
        r.Check("默认团子：能换造型（和 Mac 一样）", dango == null || app.PetMenu(dango).Any(i => i.Sub?.Count == BodyCatalog.All.Length && i.Sub.All(x => x.Id >= (int)TuftyApp.PetCmd.StyleBase && x.Id < (int)TuftyApp.PetCmd.HatBase)));

        // 拖文件给它吃：窗口接得住，文件进回收站，说一句
        r.Check("桌宠的窗口接得住拖来的文件", stage.Actors.All(x => x.AcceptsFiles));
        Here(a); a.Force(PetMode.Idle, 30);
        a.FileHover(true);
        r.Check("文件悬在身上：兴奋地问「是给我吃的吗」", a.Mode == PetMode.Excited && a.LastSaid == Text.One("pet.fileHover"), a.LastSaid);
        var f1 = Path.Combine(outDir, $"Tufty 自测-给它吃的-{Guid.NewGuid():N}.txt");
        File.WriteAllText(f1, "Tufty 自测时让桌宠吃掉的文件，可以删掉");
        int eaten = a.Stats.FilesEaten;
        int n = a.EatFiles([f1, Path.Combine(outDir, "没有这个文件.txt")]);
        r.Check("吃掉 1 个（不存在的那个跳过），原处没了", n == 1 && !File.Exists(f1));
        r.Check("记下吃了几个，说回收站里还能找回", a.Stats.FilesEaten == eaten + 1 && a.LastSaid == Text.One("pet.ateFiles", ("个数", "1")), a.LastSaid);
        r.Note("吃掉的测试文件在回收站里（名字带「Tufty 自测」），可以清掉");
        a.EatFiles([Path.Combine(outDir, "也没有.txt")]);
        r.Check("一个都没吃成：说咬不动", a.LastSaid == Text.One("pet.cannotEat"), a.LastSaid);
    }

    /// 真的感官（W6）：读得到系统的读数；下载、截图在副本自己的假文件夹里真的放文件，看桌宠有没有反应。
    /// 不碰你的剪贴板（复制只看读不读得到计数），不读文件内容
    IEnumerable<Pause> SensorSection()
    {
        r.Section("电脑联动（真的感官）");
        r.Check("读得到多久没碰键鼠", WinRead.SecondsSinceInput() >= 0, $"{WinRead.SecondsSinceInput():0.0} 秒");
        var t1 = WinRead.CpuTicks();
        yield return Sleep(1.0);
        var t2 = WinRead.CpuTicks();
        double load = t1 is { } a1 && t2 is { } a2 && a2.Total > a1.Total ? (double)(a2.Busy - a1.Busy) / (a2.Total - a1.Total) : -1;
        r.Check("读得到 CPU 占用（0~100%）", load is >= 0 and <= 1, $"{load:P0}");
        var bat = WinRead.Battery();
        r.Check("电量：有电池就读得到；没有就不在设置里出现", bat != null ? app.Links.Ready.Contains(PetLink.Battery) : app.Links.Unavailable.Contains(PetLink.Battery)
                && app.SettingsStateNow().Links.All(l => l.Id != "battery"), bat is { } b ? $"{b.Percent}% 插电={b.OnAC}" : "这台没有电池");
        r.Check("读得到剪贴板「变了几次」（不读内容；刚开机还没复制过是 0）", WinRead.ClipboardCount() >= 0, $"{WinRead.ClipboardCount()}");
        r.Note($"前台程序：{Path.GetFileName(WinRead.ForegroundExe() ?? "（读不到）")}；Game Bar 认得的游戏 {WinRead.KnownGames().Count} 个；正在用麦克风的会议程序：{WinRead.MeetingAppUsingMic() ?? "没有"}");
        r.Check("测试副本：看的是副本里的假文件夹，不碰你真的「下载」「屏幕截图」",
            app.DownloadsFolder.StartsWith(app.Store.Root) && app.ScreenshotsFolder.StartsWith(app.Store.Root));
        var ready = new[] { PetLink.Heat, PetLink.Apps, PetLink.Copy, PetLink.Screenshot, PetLink.Downloads };
        r.Check("设置页：这几项能开关了，没做的（日历、打字）还写着「还在做」", ready.Append(PetLink.Pomodoro).All(l => app.ReadyLinks.Contains(l)) && ready.All(l => app.Links.Ready.Contains(l))
            && app.SettingsStateNow().Links.Where(l => l.Ready).Select(l => l.Id).Order().SequenceEqual(app.ReadyLinks.Select(Text.KeyOf).Order()));

        // 设置里开关：感官跟着开、关
        app.SetLink("copy", true);
        r.Check("打开「复制」：感官开始读", app.Links.IsEnabled(PetLink.Copy) && app.Store.LoadSettings().LinkSwitches["copy"]);
        app.SetLink("copy", false);
        r.Check("关掉：感官停了、存下来了", !app.Links.IsEnabled(PetLink.Copy) && !app.Store.LoadSettings().LinkSwitches["copy"]);
        app.SettingsModel.Send(new SettingsAction.SetSensor("idle", false));
        r.Check("关掉「离开时睡觉」：存进设置", !app.Sensors.IsEnabled("idle") && app.Store.LoadSettings().DisabledSensors.Contains("idle"));
        app.SettingsModel.Send(new SettingsAction.SetSensor("idle", true));
        r.Check("再打开", app.Sensors.IsEnabled("idle") && !app.Store.LoadSettings().DisabledSensors.Contains("idle"));
        app.Sensors.SetEnabled("idle", false);                // 下面还要测，先不让它管

        foreach (var p in stage.Actors) { Here(p); p.NoteInteraction(); p.Force(PetMode.Idle, 30); }
        stage.ResetLinkCooldowns();
        yield return Until(5, () => stage.Pending == 0);

        // 截图：在假的「屏幕截图」文件夹里放一张新图
        app.SetLink("screenshot", true);
        yield return Sleep(0.3);
        int before = app.Bus.History.Count;
        File.WriteAllBytes(Path.Combine(app.ScreenshotsFolder, $"屏幕截图 {DateTime.Now:yyyy-MM-dd HHmmss}.png"), [0x89, 0x50, 0x4E, 0x47]);
        yield return Until(4, () => app.Bus.History.Skip(before).Any(h => h.Event is PetEvent.Computer { Happening: Happening.Screenshot }));
        r.Check("新截图：有一只比耶", ok);
        File.WriteAllBytes(Path.Combine(app.ScreenshotsFolder, "说明.txt"), [1]);
        yield return Sleep(1.0);
        r.Check("不是图片的不算", app.Bus.History.Skip(before).Count(h => h.Event is PetEvent.Computer { Happening: Happening.Screenshot }) == 1);
        app.SetLink("screenshot", false);

        // 下载：像 Chrome 那样先是 .crdownload，改名、加上「从网上下载的」标记，大小 2 秒不变才算
        app.SetLink("downloads", true);
        yield return Sleep(0.5);
        before = app.Bus.History.Count;
        string dl = app.DownloadsFolder, name = $"自测下载 {Guid.NewGuid():N}.zip";
        File.WriteAllText(Path.Combine(dl, "拖进来的.txt"), "没有网络标记：不算");
        string part = Path.Combine(dl, name + ".crdownload");
        File.WriteAllBytes(part, new byte[2000]);
        yield return Sleep(1.2);
        r.Check("下到一半（.crdownload）：不算", !app.Bus.History.Skip(before).Any(h => h.Event is PetEvent.Computer { Happening: Happening.Downloaded }));
        File.WriteAllText(part + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
        File.Move(part, Path.Combine(dl, name));
        yield return Until(8, () => app.Bus.History.Skip(before).Any(h => h.Event is PetEvent.Computer { Happening: Happening.Downloaded }));
        var got = app.Bus.History.Skip(before).Select(h => h.Event).OfType<PetEvent.Computer>().Select(c => c.Happening).OfType<Happening.Downloaded>().ToList();
        r.Check("下完了：说的是这个文件（自己拖进来的那个不算）", got.Count == 1 && got[0].Name == name && got[0].Path == Path.Combine(dl, name), string.Join("、", got.Select(g => g.Name)));
        r.Check("派了一只去叼", stage.LastDispatch.Count == 1, $"{stage.LastDispatch.Count}");
        yield return Until(30, () => stage.Actors.Any(p => p.Prop is Prop.File));    // 要先跑到屏幕边再回来，屏幕宽的话要一会儿
        r.Check("有一只把文件叼来了", ok, string.Join("、", stage.Actors.Select(p => $"{p.Name} {p.Mode}")));
        yield return Until(3, () => stage.Actors.Any(p => p.PropShown is Prop.File));
        r.Check("文件画出来了（带系统图标）", ok);
        Shot("道具-文件", [.. stage.Actors.Where(p => p.Prop is Prop.File)]);
        app.SetLink("downloads", false);
        yield return Until(5, () => stage.Actors.All(p => p.Prop is not Prop.File));
        r.Check("关掉「下载」：叼着的文件放下", ok);
    }

    /// 陪你一起打字：按键计数换成假的（不碰真键盘）；时间缩短。另外真的挂一下键盘监听看挂得上、摘得掉
    IEnumerable<Pause> TypingSection()
    {
        r.Section("陪你一起打字");
        r.Check("默认关着（不监听键盘）", !TuftyApp.IsEnabledByDefault(PetLink.Typing) && !app.Links.IsEnabled(PetLink.Typing) && !app.Typing.Listening);
        using (var real = new KeyCounter())
            r.Check("真的键盘监听挂得上（只数次数）", real.Hooked);
        uint fake = 0;
        app.Typing.FakeCounter = () => fake;
        app.Typing.Tuning = new TypingRule.Tuning { StopAfter = 3, LongAfter = 6, RestGap = 60 };
        foreach (var a in stage.Actors) { Here(a); a.NoteInteraction(); a.Force(PetMode.Idle, 30); }
        stage.ResetLinkCooldowns();
        yield return Until(5, () => stage.Pending == 0);
        app.SetLink("typing", true);
        r.Check("打开：开始数（自测用的是假的计数器）", app.Links.IsEnabled(PetLink.Typing) && !app.Typing.Listening);
        int before = app.Bus.History.Count;
        bool Saw<T>() => app.Bus.History.Skip(before).Any(h => h.Event is PetEvent.Computer { Happening: T });
        // 一下粘贴一大段（一次跳 40）：不算打字
        fake += 40;
        yield return Sleep(3.2);
        r.Check("一下子跳很多（粘贴快捷键之类）不算打字", !Saw<Happening.TypingStarted>());
        // 连着打：每 0.5 秒 3 下
        for (int i = 0; i < 24; i++) { fake += 3; yield return Sleep(0.5); }
        r.Check("连着打：有一只坐下来陪你敲键盘", Saw<Happening.TypingStarted>() && stage.Actors.Any(a => a.Prop is Prop.Keyboard),
            string.Join("、", stage.Actors.Select(a => $"{a.Name} {a.Mode} {a.Prop?.GetType().Name}")));
        r.Check("打了很久：提醒歇歇手", Saw<Happening.TypedLong>());
        yield return Until(8, () => Saw<Happening.TypingStopped>());
        r.Check("停下来一会儿：不打了", ok);
        yield return Until(5, () => stage.Actors.All(a => a.Prop is not Prop.Keyboard));
        r.Check("键盘收起来了", ok);
        app.SetLink("typing", false);
        r.Check("关掉：不数了", !app.Links.IsEnabled(PetLink.Typing));
        app.Typing.FakeCounter = null;
        app.Typing.Tuning = TypingRule.Tuning.Standard;
    }

    /// 会议前举牌提醒：在测试副本里放一个假的 .ics 文件当订阅链接（不上网）；1 分钟后开始的会，提前 1 分钟提醒
    IEnumerable<Pause> CalendarSection()
    {
        r.Section("会议前举牌提醒");
        r.Check("默认关着", !TuftyApp.IsEnabledByDefault(PetLink.Calendar));
        app.SetLink("calendar", true);
        app.RefreshSettings(force: true);
        r.Check("打开：设置里出现提前几分钟、加链接", app.SettingsModel.State.Calendars.Count == 0 && app.Links.IsEnabled(PetLink.Calendar));
        app.SettingsModel.Send(new SettingsAction.AddCalendar("会议链接"));
        app.RefreshSettings(force: true);
        r.Check("不像链接的：说一声、不加", app.Settings.CalendarFeeds.Count == 0 && app.SettingsModel.State.CalendarNote == Text.One("win.settings.calendar.bad"));

        string dir = Path.Combine(app.Store.Root, "假日历");
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "工作.ics");
        static string Utc(DateTimeOffset t) => t.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'");
        void Write(params (string Uid, string Title, DateTimeOffset Start, string Extra)[] evs)
        {
            var sb = new System.Text.StringBuilder("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nX-WR-CALNAME:自测日历\r\n");
            foreach (var (uid, title, start, extra) in evs)
                sb.Append($"BEGIN:VEVENT\r\nUID:{uid}\r\nDTSTART:{Utc(start)}\r\nDTEND:{Utc(start.AddMinutes(30))}\r\nSUMMARY:{title}\r\n{extra}END:VEVENT\r\n");
            sb.Append("END:VCALENDAR\r\n");
            File.WriteAllText(file, sb.ToString());
        }
        var soon = DateTimeOffset.Now.AddSeconds(66);
        Write(("a", "自测周会", soon, ""), ("b", "取消了的会", soon, "STATUS:CANCELLED\r\n"), ("c", "明天的会", soon.AddHours(20), ""));
        foreach (var a in stage.Actors) { Here(a); a.NoteInteraction(); a.Force(PetMode.Idle, 30); }
        stage.ResetLinkCooldowns();
        yield return Until(5, () => stage.Pending == 0);
        int before = app.Bus.History.Count;
        app.SettingsModel.Send(new SettingsAction.SetCalendarLead(1));
        app.SettingsModel.Send(new SettingsAction.AddCalendar(new Uri(file).AbsoluteUri));
        app.SettingsModel.Send(new SettingsAction.AddCalendar(new Uri(file).AbsoluteUri));
        app.RefreshSettings(force: true);
        r.Check("加了一个（同一个加两次只算一个）", app.Settings.CalendarFeeds.Count == 1 && app.SettingsModel.State.CalendarNote == Text.One("win.settings.calendar.dup")
            && app.Store.LoadSettings().CalendarFeeds.Count == 1 && app.Store.LoadSettings().CalendarLead == 1);
        bool Loaded()
        {
            app.RefreshSettings(force: true);
            return app.SettingsModel.State.Calendars is [{ Name: "自测日历" } c] && c.Status == Text.One("win.settings.calendar.status.ok", ("个数", "2"));
        }
        yield return Until(6, Loaded);
        r.Check("读到了：日历名字、接下来有 2 个会（取消的不算）", ok, string.Join(" / ", app.SettingsModel.State.Calendars.Select(c => $"{c.Name} {c.Status}")));
        yield return Until(7, () => app.Store.LoadSettings().CalendarFeeds[0].Name == "自测日历");
        r.Check("日历名字记进设置（下次没联网也知道叫什么）", ok);
        SettingsShot("settings-calendar");
        bool Signed() => app.Bus.History.Skip(before).Any(h => h.Event is PetEvent.Computer { Happening: Happening.MeetingSoon });
        yield return Until(12, Signed);
        var sign = app.Bus.History.Skip(before).Select(h => h.Event).OfType<PetEvent.Computer>().Select(c => c.Happening).OfType<Happening.MeetingSoon>().FirstOrDefault();
        r.Check("开会前 1 分钟：举牌，写着会名和时间（取消的那个不算）", sign != null && sign.Title == "自测周会" && sign.Time == $"{soon.ToLocalTime().Hour}:{soon.ToLocalTime().Minute:00}",
            sign is null ? "没举牌" : $"{sign.Title} {sign.Time}");
        yield return Until(10, () => stage.Actors.Any(a => a.Prop is Prop.Sign));
        r.Check("有一只举着牌子", ok);
        yield return Sleep(2.5);
        r.Check("同一个会只提醒一次", app.Bus.History.Skip(before).Count(h => h.Event is PetEvent.Computer { Happening: Happening.MeetingSoon }) == 1);

        // 不看这个日历：新加的会不提醒
        string id = app.Settings.CalendarFeeds[0].Id;
        app.SettingsModel.Send(new SettingsAction.SetCalendarOn(id, false));
        r.Check("取消勾选：记进设置", app.Store.LoadSettings().CalendarsOff.Contains(id));
        Write(("d", "不该提醒的会", DateTimeOffset.Now.AddSeconds(63), ""));
        app.Calendar.Reader.LoadSoon(app.Settings.CalendarFeeds[0].Url);
        before = app.Bus.History.Count;
        yield return Sleep(6);
        r.Check("不看的日历：不提醒", !Signed());
        app.SettingsModel.Send(new SettingsAction.RemoveCalendar(id));
        app.RefreshSettings(force: true);
        r.Check("移除：链接和勾选都清掉", app.Settings.CalendarFeeds.Count == 0 && !app.Settings.CalendarsOff.Contains(id) && app.SettingsModel.State.Calendars.Count == 0);
        app.SetLink("calendar", false);
        app.SettingsModel.Send(new SettingsAction.SetCalendarLead(5));
        yield return Until(8, () => stage.Actors.All(a => a.Prop is not Prop.Sign));
        r.Check("关掉：牌子放下", ok);
    }

    /// 分享、导入：存成文件、复制文件、导入自己存的、导入 Mac 做的、坏文件、同意没勾不导入。对话框换成直接给路径（不弹窗）
    IEnumerable<Pause> ShareSection()
    {
        r.Section("分享、导入");
        var one = Make("分享一号", new SKColor(0xD8, 0x8F, 0x9F));
        var m = app.PetsModel;
        app.PetsWin.Show(null, focus: false);
        yield return Sleep(0.4);
        app.Perform(new PetAction.Share(one.Id));
        yield return Sleep(0.4);
        r.Check("「分享…」：打开它的详情，浮起分享卡片", m.OpenId == one.Id && m.Share?.PetID == one.Id && m.Share is { CanShareVoice: false });
        SavePng(app.PetsWin.Render(), "share-card");
        r.Check("默认团子不能分享", !PetsModel.CanShare(new PetInfo(Guid.Empty, "团子", null, 50, 50, PetStatus.OnDesk) { IsDefault = true }));

        // 存成文件
        string dir = Path.Combine(outDir, "share");
        Directory.CreateDirectory(dir);
        string? suggested = null;
        app.TestSavePath = name => { suggested = name; return Path.Combine(dir, name); };
        app.Perform(new PetAction.SavePack(one.Id, "这是你!", false));
        app.TestSavePath = null;
        string saved = Path.Combine(dir, suggested ?? "?");
        PetPack? back = null;
        try { back = PetPack.Read(saved); } catch (Exception) { }
        r.Check("存成文件：默认文件名是名字、读得回来、留言在里面", suggested == "分享一号.tufty" && back is { Name: "分享一号", Note: "这是你!" }, suggested ?? "");
        r.Check("卡片收起，底部提示「存好了」（带「在文件夹中显示」）", m.Share == null && m.Notice is { IsError: false, Reveal: not null } n1 && n1.Text.Contains("分享一号.tufty"));

        // 复制文件：剪贴板空着就真的放进去（试完清空）；里面有你的东西就不碰
        bool clipEmpty = false;
        try { clipEmpty = !System.Windows.Clipboard.ContainsText() && !System.Windows.Clipboard.ContainsFileDropList() && !System.Windows.Clipboard.ContainsImage(); } catch (Exception) { }
        string? copied = null;
        if (!clipEmpty) app.TestClipboard = p => copied = p;
        app.Perform(new PetAction.Share(one.Id));
        app.Perform(new PetAction.CopyPack(one.Id, "", false));
        app.TestClipboard = null;
        if (clipEmpty)
        {
            // 剪贴板偶尔被别的程序（剪贴板历史、输入法）占着一下：多读几次
            for (int tries = 0; tries < 5 && copied == null; tries++)
            {
                try { copied = System.Windows.Clipboard.GetFileDropList().Cast<string>().FirstOrDefault(); } catch (Exception) { }
                if (copied == null) yield return Sleep(0.2);
            }
            try { System.Windows.Clipboard.Clear(); } catch (Exception) { }
        }
        r.Check("复制文件：剪贴板里是这个 .tufty 文件（到聊天窗口里粘贴就能发）", copied != null && copied == app.LastPackFile && File.Exists(copied)
            && Path.GetFileName(copied) == "分享一号.tufty" && m.Notice?.Text == Text.One("win.app.share.copied"),
            (clipEmpty ? "真的剪贴板（试完清空了）" : "剪贴板里有你的东西，没碰") + $" 读到 {copied ?? "空"} / 写的 {app.LastPackFile ?? "空"} / 提示 {m.Notice?.Text}");

        // 导入自己存的：同一只，提醒「已经有了」
        app.Perform(new PetAction.ImportFile(saved));
        yield return Sleep(0.3);
        r.Check("打开桌宠包：弹确认卡片，看得出是同一只", m.Importing is { Name: "分享一号" } d1 && d1.SameNames.Contains("分享一号") && d1.Note == "这是你!" && d1.Portrait != null);
        SavePng(app.PetsWin.Render(), "import-card");
        int before = app.Store.ListPets().Count;
        app.Perform(new PetAction.ConfirmImport(m.Importing!.Id, false));
        r.Check("没勾「照片里的人同意」：不导入", app.Store.ListPets().Count == before && m.Importing != null);
        app.Perform(new PetAction.ConfirmImport(m.Importing!.Id, true));
        yield return Sleep(0.5);
        var got = app.Store.ListPets().Where(p => p.Name == "分享一号" && p.Id != one.Id).ToList();
        r.Check("勾了再导入：多了一只，在桌面上，打开它的详情", app.Store.ListPets().Count == before + 1 && got.Count == 1 && stage.Actor(got[0].Id) != null && m.OpenId == got[0].Id && m.Importing == null);
        r.Check("它说「嗨! 我是……」", got.Count == 1 && stage.Actor(got[0].Id)?.LastSaid == Text.One("app.say.imported", ("名字", "分享一号")));

        // Mac 做的桌宠包
        string? macPack = null;
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null && macPack == null; d = d.Parent)
        {
            var f = Path.Combine(d.FullName, "tests", "Tufty.Core.Tests", "Fixtures", "mac-pack.tufty");
            if (File.Exists(f)) macPack = f;
        }
        if (macPack != null)
        {
            app.Perform(new PetAction.ImportFile(macPack));
            var md = m.Importing;
            r.Check("Mac 做的桌宠包：读得出来", md != null && md.Name.Length > 0 && md.Contents.Count > 0, md?.Name ?? "");
            if (md != null)
            {
                app.SetPetsHidden(true);
                app.Perform(new PetAction.ConfirmImport(md.Id, true));
                r.Check("隐藏时导入只显示新成员", !stage.IsConcealed && stage.Actors.Count == 1 && stage.Actor(got.FirstOrDefault()?.Id) == null);
            }
            yield return Sleep(0.4);
            r.Check("Mac 做的导进来了，在桌面上", md != null && app.Store.ListPets().Any(p => p.Name == md.Name) && stage.Actors.Any(a => a.Name == md.Name));
        }
        else r.Note("没找到 Mac 的桌宠包样本（tests/…/Fixtures/mac-pack.tufty），跳过");

        // 双击 .tufty：又开一个 Tufty（同一份数据），它把文件交给已经在跑的这个，自己马上退出
        m.CancelImport();
        if (Environment.ProcessPath is { } exe)
        {
            var child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, $"\"{saved}\"") { UseShellExecute = false, CreateNoWindow = true });
            yield return Until(10, () => child != null && child.HasExited && m.Importing != null);
            r.Check("双击 .tufty（Tufty 已经开着）：交给开着的这个，弹确认卡片", ok && child!.ExitCode == 0 && m.Importing is { Name: "分享一号" },
                child is { HasExited: true } ? $"退出码 {child.ExitCode}" : "还没退出");
            m.CancelImport();
        }

        // 坏文件
        string bad = Path.Combine(dir, "坏的.tufty");
        File.WriteAllText(bad, "不是桌宠包");
        app.Perform(new PetAction.ImportFile(bad));
        r.Check("坏文件：说明原因，什么都不导入", m.Importing == null && m.Notice is { IsError: true } n2 && n2.Text.Contains("坏的.tufty")
            && n2.Text.Contains(PetPack.MessageFor(PetPack.ReadError.NotAPack)), m.Notice?.Text ?? "");
        SavePng(app.PetsWin.Render(), "share-bad-notice");
        m.SetDropping(true);
        SavePng(app.PetsWin.Render(), "share-drop");
        m.SetDropping(false);
        r.Check("文件名规则：不能用的字符换掉、Windows 保留名换成「桌宠」",
            ShareRules.FileName("a/b:c?") == "a-b-c-.tufty" && ShareRules.FileName("CON") == Text.One("share.fileName.fallback") + ".tufty"
            && ShareRules.FileName("...  ") == Text.One("share.fileName.fallback") + ".tufty" && ShareRules.IsPackFile(@"C:\x\A.DESKPET") && !ShareRules.IsPackFile("a.png"));
        m.SetNotice(null);
        app.PetsWin.Close();
    }

    // MARK: 鼠标跟班

    /// 编好的指针路线（不动真鼠标）：At 随时间变（Path），按键一次给一下
    sealed class ScriptPointer : IPointerSource
    {
        public Func<double, Vec> Path = _ => default;
        public readonly List<PointerClick> Clicks = [];
        public bool Down;
        public Vec Last;
        public PointerInput Read(double now)
        {
            Last = Path(now);
            var c = Clicks.ToArray();
            Clicks.Clear();
            return new PointerInput(Last, c, Down);
        }
        public void Stop() { }
    }

    /// 跟班的窗口（加上桌面上的桌宠）拼成一张图，指针画成一个小箭头（看挡没挡住）。只截 Tufty 自己的窗口
    void TagShot(string name, TagalongActor t, Vec tip, IEnumerable<PetActor>? pets = null)
    {
        var parts = new List<(SKImage Img, Box Frame)>();
        foreach (var a in pets ?? []) if (a.Snapshot() is { } pi) parts.Add((pi, a.WindowFrame));
        if (t.Snapshot() is { } img) parts.Add((img, t.WindowFrame));
        if (parts.Count == 0) return;
        double pad = 30 * Px;
        var box = parts.Select(p => p.Frame).Aggregate((x, y) => new Box(Math.Min(x.MinX, y.MinX), Math.Min(x.MinY, y.MinY), Math.Max(x.MaxX, y.MaxX), Math.Max(x.MaxY, y.MaxY)));
        box = new Box(Math.Min(box.MinX, tip.X), Math.Min(box.MinY, tip.Y - 30 * Px), Math.Max(box.MaxX, tip.X + 20 * Px), Math.Max(box.MaxY, tip.Y)).Inset(-pad, -pad);
        using var surface = SKSurface.Create(new SKImageInfo((int)Math.Ceiling(box.Width), (int)Math.Ceiling(box.Height)));
        var c = surface.Canvas;
        c.Clear(new SKColor(219, 227, 237));
        foreach (var (pimg, f) in parts)
            c.DrawImage(pimg, SKRect.Create((float)(f.MinX - box.MinX), (float)(box.MaxY - f.MaxY), (float)f.Width, (float)f.Height), new SKSamplingOptions(SKFilterMode.Linear));
        // Windows 的箭头指针（标准大小）
        float k = (float)Px, x0 = (float)(tip.X - box.MinX), y0 = (float)(box.MaxY - tip.Y);
        using var pb = new SKPathBuilder();
        pb.MoveTo(0, 0); pb.LineTo(0, 17); pb.LineTo(4, 13); pb.LineTo(7, 20); pb.LineTo(9.5f, 19); pb.LineTo(6.5f, 12); pb.LineTo(12, 12); pb.Close();
        using var arrow = pb.Detach();
        c.Save(); c.Translate(x0, y0); c.Scale(k);
        using (var fill = new SKPaint { IsAntialias = true, Color = SKColors.White }) c.DrawPath(arrow, fill);
        using (var edge = new SKPaint { IsAntialias = true, Color = SKColors.Black, Style = SKPaintStyle.Stroke, StrokeWidth = 1 }) c.DrawPath(arrow, edge);
        c.Restore();
        shotIndex++;
        using var png = surface.Snapshot().Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(outDir, $"a{shotIndex:00}-{name}.png"), png.ToArray());
        foreach (var p in parts) p.Img.Dispose();
    }

    /// 鼠标跟班：从右键菜单派一只去、跟着编好的指针路线跑、按键、晃晕、睡着、说话、贴着屏幕边、大小、
    /// 隐藏 / 全屏时不露面、托盘菜单和设置、换回桌面。指针是编好的路线，不动你的真鼠标
    IEnumerable<Pause> TagalongSection()
    {
        r.Section("鼠标跟班");
        var vf = Main.Visible;
        var ptr = new ScriptPointer();
        var home = new Vec(vf.MidX, vf.MidY + 100 * Px);
        ptr.Path = _ => home;
        stage.TagalongPointer = () => ptr;
        var prof = Make("跟班一号", new SKColor(0x9C, 0xC8, 0x8E));
        app.PutOnDesk(prof);
        var a = stage.Actor(prof.Id)!;
        yield return Until(8, () => OnFloor(a));
        Here(a);
        var deskStart = a.Feet;

        // 右键菜单「当鼠标跟班」
        var menu = app.PetMenu(a);
        r.Check("右键菜单有「当鼠标跟班」", menu.Any(i => i.Id == (int)TuftyApp.PetCmd.Follow && i.Text == Text.One("menu.pet.follow")));
        nint fg = Native.GetForegroundWindow();
        app.RunPet(a, (int)TuftyApp.PetCmd.Follow);
        var t = stage.Tagalong;
        if (t == null) { r.Check("派出了跟班", false); yield break; }
        r.Check("桌面上的窗口收起来，跟班的窗口出来", a.IsFollowing && !a.WindowVisible && t.WindowVisible && Native.IsWindowVisible(t.WindowHandle) != 0);
        long ex = Native.GetWindowLongPtrW(t.WindowHandle, Native.GWL_EXSTYLE);
        r.Check("跟班的窗口点不到（鼠标穿过去）、在最上面、不抢焦点",
            (ex & Native.WS_EX_TRANSPARENT) != 0 && (ex & Native.WS_EX_TOPMOST) != 0 && (ex & Native.WS_EX_NOACTIVATE) != 0 && Native.GetForegroundWindow() == fg);
        r.Check("出发时说一句（气泡在跟班旁边）", Text.Lines("app.say.follow.start").Any(l => t.LastSaid.Contains(l.TrimEnd('!', '！', '~'))) && t.BubbleText != null, t.LastSaid);
        var saved = app.Store.LoadSettings();
        r.Check("记下来了（重开还是它）", saved.TagalongOn && saved.TagalongID == prof.Id);
        r.Check("面板、我的桌宠里是「当跟班中」", app.PetInfos().First(p => p.Id == prof.Id).Status == PetStatus.Following);
        yield return Sleep(0.15);
        TagShot("跟班-出发", t, home, stage.DeskActors);
        r.Check("从桌面上那只的位置出发（跑过去，不是直接出现）", (t.Feet - deskStart).Length < (t.Motion.Spot(home) - deskStart).Length - 10 * Px);
        yield return Until(5, () => t.Motion.Pose == TagPose.Sit && (t.Feet - t.Motion.Spot(home)).Length < 1);
        r.Check("跑到指针右下坐下", ok, $"{t.Motion.Pose} {t.Feet} → {t.Motion.Spot(home)}");
        r.Check("没挡住箭头尖", !t.BodyRect.Inset(-9 * Px, -9 * Px).Contains(home));
        yield return Until(4, () => t.BubbleText == null);
        yield return Sleep(0.4);
        TagShot("跟班-坐着", t, home);

        // 重现起点正好在指针避让矩形左上角的情况。只移动自测角色。
        double clearance = (Tagalong.TipMargin + 6) * t.Motion.Unit;
        t.Motion.Place(home + new Vec(-t.Motion.Size.X / 2 - clearance, clearance), app.Now);
        yield return Until(5, () => t.Motion.Pose == TagPose.Sit && (t.Feet - t.Motion.Spot(home)).Length < 1);
        r.Check("从左上绕行拐角追到右下并坐稳", ok && !t.BodyRect.Inset(-9 * Px, -9 * Px).Contains(home));

        // 指针划过去：跑（远了冲刺）
        var to = new Vec(vf.MinX + vf.Width * 0.25, vf.MidY);
        double t0 = app.Now;
        ptr.Path = now => { double q = Math.Clamp((now - t0) / 0.6, 0, 1); return new Vec(home.X + (to.X - home.X) * q, home.Y + (to.Y - home.Y) * q); };
        var poses = new HashSet<TagPose>();
        bool shotRun = false;
        yield return Until(4, () =>
        {
            poses.Add(t.Motion.Pose);
            if (!shotRun && t.Motion.Pose is TagPose.Run or TagPose.Dash && app.Now - t0 > 0.25) { shotRun = true; TagShot("跟班-跑", t, ptr.Last); }
            return app.Now - t0 > 1 && t.Motion.Pose == TagPose.Sit;
        });
        r.Check("追过去：跑、冲刺，追上了坐下", poses.Contains(TagPose.Run) || poses.Contains(TagPose.Dash), string.Join(",", poses));
        r.Check("追上了", ok && (t.Feet - t.Motion.Spot(to)).Length < 1);

        // 按住拖东西：小跑帮忙搬（顶个小纸箱）
        ptr.Down = true;
        t0 = app.Now;
        var to2 = new Vec(vf.MidX, vf.MidY - 60 * Px);
        ptr.Path = now => { double q = Math.Clamp((now - t0) / 1.2, 0, 1); return new Vec(to.X + (to2.X - to.X) * q, to.Y + (to2.Y - to.Y) * q); };
        yield return Until(2, () => t.Motion.Pose == TagPose.Carry && app.Now - t0 > 0.4);
        r.Check("按着鼠标拖着走：小跑帮忙搬", ok);
        TagShot("跟班-帮忙搬", t, ptr.Last);
        ptr.Down = false;
        yield return Until(4, () => t.Motion.Pose == TagPose.Sit);

        // 仅切换测试角色的动画偏好，不改系统设置。两种偏好都要通过。
        var previousMotion = t.ReduceMotionOverride;
        t.ReduceMotionOverride = false;
        // 按鼠标：单击蹦、双击转圈、右键歪头
        ptr.Clicks.Add(PointerClick.Single);
        yield return Until(1, () => t.Motion.Action == TagAction.Hop && t.Motion.Lift > t.Motion.Size.Y * 0.15);
        r.Check("单击：蹦一下", ok && !t.Motion.ReduceMotion, $"动画减弱={t.Motion.ReduceMotion}, 动作={t.Motion.Action}, 高度={t.Motion.Lift}");
        TagShot("跟班-蹦", t, ptr.Last);
        yield return Until(1, () => t.Motion.Action == null && t.Motion.Lift == 0);
        ptr.Clicks.Add(PointerClick.Double);
        yield return Until(1, () => t.Motion.Action == TagAction.Spin && t.Motion.ActionProgress > 0.2);
        r.Check("双击：转个圈", ok);
        TagShot("跟班-转圈", t, ptr.Last);
        yield return Until(1.5, () => t.Motion.Action == null);
        ptr.Clicks.Add(PointerClick.Right);
        yield return Until(1, () => t.Motion.Action == TagAction.Tilt && t.Motion.ActionProgress > 0.4);
        r.Check("右键：歪头看", ok);
        TagShot("跟班-歪头", t, ptr.Last);
        yield return Until(1.5, () => t.Motion.Action == null);

        t.ReduceMotionOverride = true;
        ptr.Clicks.Add(PointerClick.Single);
        yield return Until(1, () => t.Motion.Action == TagAction.Hop && t.Motion.ActionProgress > 0.2);
        r.Check("减弱动画：单击有回应但不离地", ok && t.Motion.ReduceMotion && t.Motion.Lift == 0);
        yield return Until(1, () => t.Motion.Action == null);
        ptr.Clicks.Add(PointerClick.Double);
        yield return Until(1, () => t.Motion.Action == TagAction.Tilt && t.Motion.ActionProgress > 0.2);
        r.Check("减弱动画：双击歪头代替转圈", ok && t.Motion.Lift == 0);
        yield return Until(1.5, () => t.Motion.Action == null);
        t.ReduceMotionOverride = previousMotion;

        // 快速来回晃指针：晕了（冒星星）
        var mid = ptr.Last;
        t0 = app.Now;
        int spawned = t.ParticlesSpawned;
        ptr.Path = now => new Vec(mid.X + 150 * Px * Math.Sin((now - t0) * 2 * Math.PI * 3), mid.Y);
        yield return Until(3, () => t.Motion.Pose == TagPose.Dizzy);
        r.Check("快速来回晃：晕了", ok);
        yield return Sleep(0.3);
        ptr.Path = _ => mid;
        yield return Sleep(0.1);
        TagShot("跟班-晕了", t, mid);
        r.Check("晕的时候冒 💫", t.ParticlesSpawned > spawned);
        yield return Until(4, () => t.Motion.Pose == TagPose.Sit);
        r.Check("过一会儿缓过来", ok);

        // 停久了：趴下、睡着（假装停了 30 秒、2 分钟，不真等）；挪一下醒
        t.Motion.PretendIdle(31, app.Now);
        yield return Until(1, () => t.Motion.Pose == TagPose.Lie);
        r.Check("停了 30 秒：打个哈欠趴下", ok);
        yield return Sleep(0.5);
        TagShot("跟班-趴着", t, mid);
        t.Motion.PretendIdle(121, app.Now);
        yield return Until(1, () => t.Motion.Pose == TagPose.Sleep);
        r.Check("停了 2 分钟：睡着", ok);
        yield return Until(3.5, () => t.ParticleCount > 0);
        r.Check("睡着冒 💤", ok);
        yield return Sleep(0.5);
        TagShot("跟班-睡着", t, mid);
        var near = new Vec(mid.X + 40 * Px, mid.Y);
        ptr.Path = _ => near;
        yield return Until(1, () => t.Motion.Pose != TagPose.Sleep);
        r.Check("指针挪开：吓一跳醒过来", ok && t.Motion.Action == TagAction.Startle);
        yield return Until(3, () => t.Motion.Pose == TagPose.Sit && t.Motion.Action == null);

        // 说话：气泡在跟班头上，不压着箭头，窗口把气泡框进去
        a.Say("我跟着你呢，去哪都行!", 4, flavored: false);
        yield return Sleep(0.4);
        var bf = t.BubbleFrame;
        r.Check("说的话冒在跟班头上", t.BubbleText == "我跟着你呢，去哪都行!" && a.BubbleText == null && bf != null);
        if (bf is { } b1)
        {
            var arrowBox = new Box(near.X, near.Y - 20 * Px, near.X + 12 * Px, near.Y);
            r.Check("气泡不压着箭头", b1.Intersect(arrowBox) == null, $"{b1} 箭头 {arrowBox}");
            var wf = t.WindowFrame;
            r.Check("窗口把气泡框进去", wf.MinX <= b1.MinX && wf.MaxX >= b1.MaxX && wf.MinY <= b1.MinY && wf.MaxY >= b1.MaxY);
        }
        TagShot("跟班-说话", t, near);

        // 贴着屏幕右下角：换到指针左上
        var corner = new Vec(vf.MaxX - 20 * Px, vf.MinY + 30 * Px);
        t0 = app.Now;
        ptr.Path = now => { double q = Math.Clamp((now - t0) / 0.5, 0, 1); return new Vec(near.X + (corner.X - near.X) * q, near.Y + (corner.Y - near.Y) * q); };
        yield return Until(4, () => app.Now - t0 > 0.6 && t.Motion.Pose == TagPose.Sit);
        r.Check("屏幕右下角：换到指针左上，整个在屏幕里", ok && t.Motion.Side == (-1, 1) && t.BodyRect.MinX >= vf.MinX && t.BodyRect.MaxX <= vf.MaxX && t.BodyRect.MinY >= vf.MinY - 0.5,
            $"{t.Motion.Side} {t.BodyRect}");
        a.Say("角落里也跟着!", 3, flavored: false);
        yield return Sleep(0.4);
        r.Check("角落里气泡也在屏幕里", t.BubbleFrame is { } b2 && b2.MinX >= vf.MinX && b2.MaxX <= vf.MaxX && b2.MaxY <= vf.MaxY);
        TagShot("跟班-屏幕角上说话", t, corner);
        yield return Until(4, () => t.BubbleText == null);

        // 大小三档
        ptr.Path = _ => home;
        yield return Until(4, () => t.Motion.Pose == TagPose.Sit && (t.Feet - t.Motion.Spot(home)).Length < 1);
        foreach (var s in new[] { TagalongSize.Small, TagalongSize.Large, TagalongSize.Medium })
        {
            app.Run((TuftyApp.Cmd)(TuftyApp.TagSizeBase + (int)s));
            yield return Until(2, () => (t.Feet - t.Motion.Spot(home)).Length < 1 && t.Motion.Pose == TagPose.Sit);
            yield return Sleep(0.2);
            r.Check($"托盘菜单换大小：{s.Title()}", Math.Abs(t.Scale - stage.PetScale * s.Factor()) < 1e-6 && app.Settings.TagalongSize == s && app.Store.LoadSettings().TagalongSize == s);
            TagShot($"跟班-大小-{Text.KeyOf(s)}", t, home);
        }

        // 托盘菜单、设置
        var fm = app.FollowerMenu();
        r.Check("托盘菜单「鼠标跟班：跟班一号」，它那项打勾", fm.Text == Text.One("menu.status.follower.title", ("名字", "跟班一号"))
            && fm.Sub!.Any(i => i.Text == "跟班一号" && i.Checked) && app.TrayMenu().Any(i => i.Text == fm.Text));
        var st = app.SettingsStateNow();
        r.Check("设置页：跟班是它", st.TagalongID == prof.Id && st.TagalongOptions.Any(o => o.Id == prof.Id));
        r.Check("右键别的桌宠能叫它回来", stage.DeskActors.FirstOrDefault() is { } other && app.PetMenu(other).Any(i => i.Id == (int)TuftyApp.PetCmd.FollowBack));
        app.RefreshSettings(force: true);
        SettingsShot("跟班-设置");
        app.RefreshPanel();
        app.PanelModel.Select(prof.Id);
        r.Check("面板上它的那一行：开关在「跟着鼠标」", app.PanelModel.Selected?.Status == PetStatus.Following);
        PanelShot("跟班-面板");
        app.ShowPets(prof.Id, focus: false);
        yield return Sleep(0.4);
        SavePng(app.PetsWin.Render(), "跟班-我的桌宠");
        app.PetsWin.Close();

        // 隐藏全部、全屏时不露面
        app.SetPetsHidden(true);
        yield return Sleep(0.2);
        r.Check("隐藏全部桌宠：跟班也不见", !t.Shown && Native.IsWindowVisible(t.WindowHandle) == 0);
        app.SetPetsHidden(false);
        yield return Sleep(0.2);
        r.Check("显示出来：跟班回来", t.Shown && Native.IsWindowVisible(t.WindowHandle) != 0);
        stage.TestFullscreen = true; stage.CheckFullscreenNow();
        r.Check("全屏看视频、玩游戏时先不跟", !t.Shown);
        stage.TestFullscreen = false; stage.CheckFullscreenNow();
        r.Check("退出全屏接着跟", t.Shown);

        // 投喂：直接喂（不掉食物）
        int foods = stage.FoodCount;
        var hs = a.Stats; hs.Hunger = 30; a.Stats = hs;
        app.Perform(new PetAction.Feed(prof.Id));
        r.Check("投喂跟班：直接吃（不掉食物）", stage.FoodCount == foods && a.Hunger > 30);

        // 真鼠标：只读位置（不按、不挪）
        var real = new SystemPointer().Read(app.Now);
        var desktopCursor = app.Desk.Cursor;
        r.Check("真鼠标读得到位置（和系统说的一样）", real.Valid && desktopCursor is { } cursor
            && (real.Location - cursor).Length < 2, $"{real.Location} / {desktopCursor}");

        // 托盘菜单「不要跟班」：从跟班那儿掉回桌面
        var at = t.Feet;
        app.Run((TuftyApp.Cmd)TuftyApp.FollowerBase);
        r.Check("不要跟班：跟班的窗口没了，桌面上的回来", stage.Tagalong == null && !a.IsFollowing && a.WindowVisible && Math.Abs(a.Feet.X - at.X) < 2);
        yield return Until(5, () => OnFloor(a));
        r.Check("从跟班那儿掉回地上", ok);
        saved = app.Store.LoadSettings();
        r.Check("记下来了：不要跟班", !saved.TagalongOn);

        // 设置页选回来、收起这只时跟班也没了
        app.PerformSetting(new SettingsAction.SetTagalong(prof.Id));
        r.Check("设置页选它当跟班", stage.Follower == a);
        app.Perform(new PetAction.PutAway(prof.Id));
        r.Check("把它收起来：跟班也没了，记下来", stage.Tagalong == null && stage.Follower == null && !app.Store.LoadSettings().TagalongOn);
        stage.TagalongPointer = null;
    }

    /// 整个设置页画成一张长图（滚到哪都看得到）
    void SettingsShot(string name)
    {
        var page = new Tufty.UI.SettingsPage(app.SettingsModel);
        var v = page.View;
        v.Width = 640;
        v.Measure(new System.Windows.Size(640, double.PositiveInfinity));
        if (v is System.Windows.Controls.Panel p && p.Children[0] is System.Windows.Controls.ScrollViewer sv && sv.Content is System.Windows.FrameworkElement content)
        {
            content.Measure(new System.Windows.Size(640, double.PositiveInfinity));
            v.Height = content.DesiredSize.Height;
        }
        v.Measure(new System.Windows.Size(640, v.Height));
        v.Arrange(new System.Windows.Rect(0, 0, 640, v.Height));
        SavePng(SettingsWindow.RenderView(v), name);
    }

    /// 面板现在的样子（不打开面板窗口，直接把同一个界面画出来）
    void PanelShot(string name)
    {
        var v = StickerPanelView.Build(app.PanelModel);
        v.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        v.Arrange(new System.Windows.Rect(v.DesiredSize));
        SavePng(SettingsWindow.RenderView(v), name);
    }

    /// 番茄钟（每段缩短成几秒）：开始 → 桌宠安静陪着看书 → 时间到自动休息 → 暂停 / 继续 / 跳过 / 结束；菜单、托盘提示、面板都跟着变
    IEnumerable<Pause> PomodoroSection()
    {
        r.Section("番茄钟");
        app.SetLink("pomodoro", false);
        r.Check("关着：面板、菜单里都没有番茄钟", app.PomodoroInfoNow() == null && app.PanelModel.Pomodoro == null && app.PomodoroMenuItem() == null);
        app.Settings.Pomodoro = new Pomodoro(new Pomodoro.Lengths(3, 2, 3));
        app.SetLink("pomodoro", true);
        var menu = app.TrayMenu().FirstOrDefault(i => i.Sub?.Any(x => x.Id == TuftyApp.PomodoroBase + (int)PomodoroCommand.Start) == true);
        r.Check("打开：托盘菜单有「番茄钟」，面板上有那一块", menu != null && app.PanelModel.Pomodoro?.Phase == Pomodoro.Phase.Idle, menu?.Text ?? "");
        r.Check("桌宠右键菜单里也有", stage.Actors.Count > 0 && app.PetMenu(stage.Actors[0]).Any(i => i.Sub?.Any(x => x.Id == TuftyApp.PomodoroBase) == true));
        foreach (var a in stage.Actors) { Here(a); a.NoteInteraction(); a.Force(PetMode.Idle, 30); }
        stage.ResetLinkCooldowns();

        app.Run((TuftyApp.Cmd)(TuftyApp.PomodoroBase + (int)PomodoroCommand.Start));
        r.Check("开始专注：大家安静下来", stage.Quiet.Reasons.Contains(QuietReason.Focus) && app.Settings.Pomodoro.CurrentPhase == Pomodoro.Phase.Focus);
        r.Check("托盘提示写着剩余时间", app.Tray.Tooltip.Contains("🍅"), app.Tray.Tooltip.Replace("\n", " / "));
        r.Check("存进设置（下次打开接着算）", app.Store.LoadSettings().Pomodoro.CurrentPhase == Pomodoro.Phase.Focus);
        yield return Sleep(0.6);
        app.RefreshPanel();
        PanelShot("番茄钟-专注中");
        yield return Until(6, () => app.Settings.Pomodoro.CurrentPhase == Pomodoro.Phase.ShortBreak);
        r.Check("时间到：自动开始休息、今天完成 1 个", ok && app.Settings.Pomodoro.DoneToday(DateTimeOffset.Now) == 1, $"{app.Settings.Pomodoro.CurrentPhase}");
        r.Check("休息时不用安静了", !stage.Quiet.Reasons.Contains(QuietReason.Focus));
        app.Perform(new PetAction.Pomodoro(PomodoroCommand.Pause));
        r.Check("面板点暂停：停住了", app.Settings.Pomodoro.IsPaused && app.PanelModel.Pomodoro?.Paused == true);
        app.RefreshPanel();
        PanelShot("番茄钟-休息暂停");
        yield return Sleep(2.5);
        r.Check("暂停时不走", app.Settings.Pomodoro.CurrentPhase == Pomodoro.Phase.ShortBreak);
        app.Perform(new PetAction.Pomodoro(PomodoroCommand.Skip));
        r.Check("跳过休息：开始下一个专注", app.Settings.Pomodoro.CurrentPhase == Pomodoro.Phase.Focus && stage.Quiet.Reasons.Contains(QuietReason.Focus));
        app.SetLink("pomodoro", false);
        r.Check("在走的时候关掉番茄钟：停下来、不再安静、托盘提示恢复",
            !app.Settings.Pomodoro.IsActive && !stage.Quiet.Reasons.Contains(QuietReason.Focus) && !app.Tray.Tooltip.Contains("🍅") && app.PanelModel.Pomodoro == null);
        app.Settings.Pomodoro = new Pomodoro();
        app.SaveSettings();
    }

    static bool Differs(System.Windows.Media.Imaging.BitmapSource x, System.Windows.Media.Imaging.BitmapSource y)
    {
        if (x.PixelWidth != y.PixelWidth || x.PixelHeight != y.PixelHeight) return true;
        int stride = x.PixelWidth * 4;
        var a = new byte[stride * x.PixelHeight]; var b = new byte[a.Length];
        x.CopyPixels(a, stride, 0); y.CopyPixels(b, stride, 0);
        long d = 0;
        for (int i = 0; i < a.Length; i++) d += Math.Abs(a[i] - b[i]);
        return d / (double)a.Length > 1;
    }

    /// 电脑联动：都是舞台派活和大脑反应（真的感官在 W5）。道具（扇子、牌子、书、键盘）这里只看大脑拿没拿，画法在 W2
    IEnumerable<Pause> Links()
    {
        r.Section("电脑联动");
        PetActor a = stage.Actors[0], b = stage.Actors[1];
        var vf = Main.Visible;
        double px = Px;
        IEnumerable<Pause> Reset()
        {
            // 上一件事还有排着队晚一点才做的反应（几只一只比一只晚）：先等它们做完，免得落到下一步里
            yield return Until(5, () => stage.Pending == 0);
            a.Recall(new Vec(vf.MidX - 170 * px, FloorY + 200 * px));
            b.Recall(new Vec(vf.MidX + 170 * px, FloorY + 200 * px));
            yield return Until(5, () => OnFloor(a) && OnFloor(b) && a.Mode != PetMode.Falling && b.Mode != PetMode.Falling);
            foreach (var p in new[] { a, b }) { Here(p); p.NoteInteraction(); p.Force(PetMode.Idle, 60); }
            stage.ResetLinkCooldowns();
            stage.ForgetMeetings();
        }

        // 1. 演示「电脑热」：大家一起拿扇子，错开一点、台词不重样；几秒后凉快了放下
        foreach (var x in Reset()) yield return x;
        app.DemoLink(PetLink.Heat);
        yield return Until(3, () => a.Prop is Prop.Fan && b.Prop is Prop.Fan);
        r.Check("演示电脑热：两只都拿起扇子", ok, $"a={a.Prop} b={b.Prop}");
        r.Check("台词不重样", a.LastSaid != b.LastSaid && a.LastSaid != "", $"a：{a.LastSaid} b：{b.LastSaid}");
        yield return Sleep(1.5);
        Shot("电脑热-扇扇子", [a, b]);
        yield return Until(9, () => a.Prop == null && b.Prop == null && !a.IsHot);
        r.Check("演示完凉快了，放下扇子", ok);

        // 2. 截图：只派一只
        foreach (var x in Reset()) yield return x;
        stage.Dispatch(new Happening.Screenshot(), force: true);
        r.Check("截图只派一只去比耶", stage.LastDispatch.Count == 1);
        if (stage.LastDispatch.FirstOrDefault().Pet is { } shotPet)
        {
            yield return Sleep(0.2);
            r.Check("比耶说「拍到我了吗」之类", Said(shotPet, "link.screenshot.say"), shotPet.LastSaid);
            Shot("截图-比耶", [shotPet]);
        }

        // 3. 下载：没打开的联动不反应；打开（演示）后叼着文件，点一下在文件夹里显示
        foreach (var x in Reset()) yield return x;
        string name = "自测下载.pdf", file = Path.Combine(Path.GetTempPath(), name);
        File.WriteAllText(file, "%PDF-1.4");
        stage.Dispatch(new Happening.Downloaded(name, file));
        r.Check("「下载」默认关着：不反应", stage.LastDispatch.Count == 0 && a.Prop == null && b.Prop == null);
        stage.Dispatch(new Happening.Downloaded(name, file), force: true);
        if (stage.LastDispatch.FirstOrDefault().Pet is not { } got) { r.Check("派了一只去拿文件", false); yield break; }
        double startX = got.Feet.X, edgeX = startX;
        string side = startX < vf.MidX ? "左" : "右";
        yield return Until(30, () =>
        {
            edgeX = startX < vf.MidX ? Math.Min(edgeX, got.Feet.X) : Math.Max(edgeX, got.Feet.X);
            return got.Prop is Prop.File && got.IsFetching;
        });
        r.Check($"小跑到{side}边屏幕边，叼起文件往回走", ok && (edgeX < vf.MinX + 90 * px || edgeX > vf.MaxX - 90 * px),
                $"出发 x={startX:0} 最远 x={edgeX:0} 屏幕 {vf.MinX:0}…{vf.MaxX:0}");
        Shot("下载-叼着跑回来", [got]);
        yield return Until(30, () => !got.IsFetching);
        r.Check("回到原来的地方，文件放在身边", ok && got.Prop is Prop.File && Math.Abs(got.Feet.X - startX) < 6 * px,
                $"x={got.Feet.X:0} 出发={startX:0} {got.Prop}");
        r.Check("说「文件到啦」之类", Said(got, "link.downloaded.say", ("文件名", name)), got.LastSaid);
        got.TestPoke();
        r.Check("点一下在文件夹里显示（这里只记下来）", revealed.SequenceEqual([file]), string.Join(",", revealed));
        r.Check("点了就收起来", got.Prop == null);
        File.Delete(file);

        // 4. 会议提醒：举牌走到屏幕中间
        foreach (var x in Reset()) yield return x;
        stage.Dispatch(new Happening.MeetingSoon("产品评审", "10:30"), force: true);
        if (stage.LastDispatch.FirstOrDefault().Pet is not { } m) { r.Check("派了一只去举牌", false); yield break; }
        yield return Until(2, () => m.Prop is Prop.Sign { Text: "10:30\n产品评审" });
        r.Check("举着会议牌子", ok, $"{m.Prop}");
        yield return Until(10, () => Math.Abs(m.Feet.X - vf.MidX) < 40 * px && m.Mode != PetMode.Walking);
        r.Check("走到屏幕中间", ok, $"x={m.Feet.X:0} 中间={vf.MidX:0}");
        Shot("会议-举牌", [m]);
        m.TestPoke();
        r.Check("点一下知道了，放下牌子", m.Prop == null);

        // 5. 番茄钟专注：坐下看书，大家安静；休息时间到叫你
        foreach (var x in Reset()) yield return x;
        stage.Dispatch(new Happening.FocusStarted(), force: true);
        yield return Until(40, () => new[] { a, b }.All(p => p.Prop is Prop.Book && p.Mode == PetMode.Sitting));
        r.Check("专注：大家都坐下看书", ok, $"a={a.Mode} {a.Prop} b={b.Mode}");
        r.Check("各自坐到近的屏幕下角，不挤在一起", new[] { a, b }.All(p => p.Feet.X > vf.MaxX - 320 * px || p.Feet.X < vf.MinX + 320 * px)
                && Math.Abs(a.Feet.X - b.Feet.X) > 50 * px, $"a.x={a.Feet.X:0} b.x={b.Feet.X:0} 屏幕 {vf.MinX:0}…{vf.MaxX:0}");
        r.Check("专注时免打扰", stage.Quiet.Reason == QuietReason.Focus);
        stage.Dispatch(new Happening.BreakStarted(), force: true);
        r.Check("休息时间到：不再安静", !stage.Quiet.IsQuiet);
        yield return Until(3, () => Said(a, "link.breakStarted.say") || Said(b, "link.breakStarted.say"));
        r.Check("叫你起来动一动", ok, $"a：{a.LastSaid} b：{b.LastSaid}");

        // 6. 打字：坐下敲小键盘
        foreach (var x in Reset()) yield return x;
        stage.Dispatch(new Happening.TypingStarted(), force: true);
        if (stage.LastDispatch.FirstOrDefault().Pet is not { } k) { r.Check("派了一只去打字", false); yield break; }
        yield return Until(3, () => k.Prop is Prop.Keyboard && k.Mode == PetMode.Sitting);
        r.Check("坐下敲键盘", ok, $"{k.Mode} {k.Prop}");
        stage.Dispatch(new Happening.TypingStopped(), force: true);
        yield return Until(3, () => k.Prop == null);      // 「不打了」大家都听，一只比一只晚一点
        r.Check("不打了就收起键盘", ok);

        // 7. 全屏免打扰：小事不反应，会议提醒照样
        foreach (var x in Reset()) yield return x;
        double taskbarFloor = FloorY;
        stage.TestFullscreen = true;
        yield return Until(3, () => stage.Quiet.Reason == QuietReason.Fullscreen);
        r.Check("全屏时进入免打扰", ok);
        double screenBottom = Main.Frame.MinY;
        yield return Until(3, () => new[] { a, b }.All(p => Math.Abs(p.Feet.Y - screenBottom) < 1 && p.Mode != PetMode.Falling));
        r.Check("全屏时任务栏不见了：落到屏幕底边", ok, $"a 脚 {a.Feet.Y:0} b 脚 {b.Feet.Y:0} 屏幕底 {screenBottom:0}");
        yield return Sleep(0.3);
        Shot("全屏-落到屏幕底边", [a, b]);
        stage.Dispatch(new Happening.Screenshot(), force: true);
        r.Check("全屏时截图不反应", stage.LastDispatch.Count == 0);
        stage.Dispatch(new Happening.MeetingSoon("周会", "11:00"), force: true);
        var urgent = stage.LastDispatch.FirstOrDefault().Pet;
        yield return Sleep(0.2);
        r.Check("会议提醒照样说", urgent != null && Said(urgent, "link.meetingSoon.say", ("时间", "11:00")), urgent?.LastSaid ?? "没派");
        urgent?.TestPoke();
        stage.TestFullscreen = false;
        yield return Until(3, () => !stage.Quiet.IsQuiet);
        r.Check("退出全屏不再安静", ok);
        yield return Until(3, () => new[] { a, b }.All(p => Math.Abs(p.Feet.Y - taskbarFloor) < 1));
        r.Check("退出全屏回到原来的地面上", ok, $"a 脚 {a.Feet.Y:0} b 脚 {b.Feet.Y:0} 地面 {taskbarFloor:0}");
        foreach (var p in new[] { a, b }) { p.NoteInteraction(); p.Force(PetMode.Idle, 5); }
    }
}
