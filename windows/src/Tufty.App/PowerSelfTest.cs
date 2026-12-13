using Tufty.Core;
using Tufty.Stage;
using Tufty.Stage.SelfTest;

namespace Tufty.App;

/// `Tufty --self-test-power [--seconds 15] [--out <文件夹>]`：每种状态待一会儿，量 Tufty 用了多少处理器时间、每秒画几帧。
/// 处理器时间就是笔记本耗电的主要来源（这台是台式机，量不了电池；真的电池在笔记本上量）。
/// 鼠标在桌宠旁边时会回到 60 帧（摸头手感），量的时候鼠标别放在桌宠身边
sealed class PowerSelfTest(TuftyApp app, string outDir, double seconds) : SelfTestScript(app, outDir, "Tufty 耗电自测（--self-test-power）", 900)
{
    Stage.Stage stage => app.Stage;
    readonly List<(string Name, double Core, double Fps)> rows = [];

    ScreenInfo Main => stage.Ground.FirstOrDefault(s => s.Primary) ?? stage.Ground[0];

    /// 量一种状态：先等它稳下来，再量 seconds 秒。keep 每帧调一次，让它一直保持这个状态
    IEnumerable<Pause> Measure(string name, Action setup, Func<bool> ready, Action? keep = null)
    {
        setup();
        yield return Until(40, () => { keep?.Invoke(); return ready(); });
        if (!ok) { r.Check($"{name}：摆好姿势", false); yield break; }
        yield return Until(1.5, () => { keep?.Invoke(); return false; });
        double c0 = Cpu.Seconds(), w0 = app.Now, d0 = PetActor.DrawSeconds, p0 = PetActor.PresentSeconds;
        int f0 = app.Frames;
        yield return Until(seconds, () => { keep?.Invoke(); return false; });
        double wall = app.Now - w0;
        double core = (Cpu.Seconds() - c0) / wall * 100, fps = (app.Frames - f0) / wall;
        rows.Add((name, core, fps));
        int frames = Math.Max(1, app.Frames - f0);
        r.Note($"{name}：一个核的 {core:0.00}%，每秒 {fps:0.0} 帧；每帧画 {(PetActor.DrawSeconds - d0) / frames * 1000:0.00} ms、贴到屏幕上 {(PetActor.PresentSeconds - p0) / frames * 1000:0.00} ms");
    }

    protected override IEnumerable<Pause> Script()
    {
        r.Note($"这台电脑：{Environment.ProcessorCount} 个逻辑核，标称 {Cpu.NominalMHz} MHz；每种状态量 {seconds:0} 秒");
        foreach (var s in stage.Ground) r.Note(s.ToString());
        r.Note($"桌面上 {stage.Actors.Count} 只桌宠");
        stage.AutoHide = false;
        yield return Sleep(1);
        var vf = Main.Visible;
        double px = Main.Scale;
        bool OnFloor(PetActor a) => Math.Abs(a.Feet.Y - vf.MinY) < 1 && a.Mode != PetMode.Falling;
        void Here() { foreach (var a in stage.Actors) a.Handle(new PetEvent.UserBack()); }
        for (int i = 0; i < stage.Actors.Count; i++) stage.Actors[i].Recall(new Vec(vf.MidX + (i % 2 == 0 ? -120 : 120) * px, vf.MinY + 50 * px));
        yield return Until(5, () => stage.Actors.All(OnFloor));

        // 走来走去（一直在动：60 帧）
        foreach (var x in Measure("走来走去", Here, () => true, () =>
        {
            foreach (var a in stage.Actors)
                if (a.Mode != PetMode.Walking) a.Force(PetMode.Walking, 60, a.Feet.X < vf.MidX ? vf.MidX + 300 * px : vf.MidX - 300 * px);
        })) yield return x;

        // 站着不动（呼吸、眨眼：安静，30 帧）
        foreach (var x in Measure("站着不动", () => { Here(); foreach (var a in stage.Actors) a.Force(PetMode.Idle, 600); },
                     () => stage.Actors.All(a => a.Mode == PetMode.Idle && OnFloor(a)),
                     () => { foreach (var a in stage.Actors) if (a.Mode != PetMode.Idle) a.Force(PetMode.Idle, 600); })) yield return x;

        foreach (var x in Measure("睡觉", () => { foreach (var a in stage.Actors) a.Force(PetMode.Sleeping, 600); },
                     () => stage.Actors.All(a => a.Mode == PetMode.Sleeping),
                     () => { foreach (var a in stage.Actors) if (a.Mode != PetMode.Sleeping) a.Force(PetMode.Sleeping, 600); })) yield return x;

        foreach (var x in Measure("躲在边上", () => { Here(); stage.SetAllDocked(true); },
                     () => stage.Actors.All(a => a.Mode == PetMode.Docked))) yield return x;
        stage.SetAllDocked(false);

        foreach (var x in Measure("全部隐藏", () => app.SetPetsHidden(true), () => stage.IsConcealed)) yield return x;
        app.SetPetsHidden(false);

        r.Note("一行汇总：" + string.Join("；", rows.Select(x => $"{x.Name} {x.Core:0.00}%/{x.Fps:0}帧")));
        File.WriteAllLines(Path.Combine(outDir, "power.csv"), ["状态,一个核的百分比,每秒帧数", .. rows.Select(x => $"{x.Name},{x.Core:0.000},{x.Fps:0.0}")]);
    }
}
