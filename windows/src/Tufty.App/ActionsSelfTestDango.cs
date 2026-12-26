using System.Diagnostics;
using SkiaSharp;
using Tufty.Core;
using Tufty.Stage;
using Tufty.Studio;
using Tufty.UI;

namespace Tufty.App;

/// C 版内置团子（P0-C）和「明明在跑却像打不开」（几种启动入口）的自测。
/// 都走 App 自己的入口（换造型、叫它露面），不发假的点击和按键；另开的 Tufty 用各自的临时数据副本，测完由自测自己结束
sealed partial class ActionsSelfTest
{
    PetStyle? launchStyle;
    PetStyle savedStyle;

    static readonly PetStyle[] DangoStyles = [PetStyle.Hoodie, PetStyle.Suit, PetStyle.Uniform, PetStyle.Cat, PetStyle.Mochi, PetStyle.Paper];

    IEnumerable<Pause> DangoSection()
    {
        r.Section("内置团子（C 版）");
        // 重启恢复：上一次自测结束时换成了别的造型，这次开出来应该穿的还是它（第一次跑时就是卫衣）
        // 上次自测结束时在数据副本里记下了留下的造型：这次读进来的设置应该就是它
        string marker = Path.Combine(app.Store.Root, "自测-团子造型.txt");
        if (File.Exists(marker))
        {
            var left = new PetStyle(File.ReadAllText(marker).Trim());
            r.Check("重启后设置里还是上次换的造型", savedStyle == left, $"上次留下 {left.RawValue}，读到 {savedStyle.RawValue}");
        }
        else r.Note("第一次在这份数据上跑：重启恢复下次再查");
        if (launchStyle is { } ls)
            r.Check("启动时默认团子穿的是上次存的造型", ls == BodyCatalog.Known(savedStyle), $"存的 {savedStyle.RawValue}，穿的 {ls.RawValue}");
        bool added = false;
        var d = stage.Actor(null);
        if (d == null)
        {
            // 数据副本里桌面上没有默认团子（有照片桌宠）：临时放一只（App 放默认团子时同样用存的造型），测完收走
            app.PutDefault();
            d = stage.Actor(null);
            added = d != null;
            r.Note("桌面上没有默认团子：临时放一只");
            if (d != null) r.Check("放出来的默认团子穿的是存的造型", d.Style == BodyCatalog.Known(savedStyle), $"存的 {savedStyle.RawValue}，穿的 {d.Style.RawValue}");
            else d = stage.Add(null, Text.One("app.default_pet.name"), null, BodyCatalog.Known(app.Settings.DefaultPetStyle));
        }
        d.Recall(new Vec(Main.Visible.MidX, FloorY + 120 * Px));
        Here(d);
        yield return Until(4, () => OnFloor(d) && d.Mode != PetMode.Falling);
        r.Check("默认团子用的是 C 版画法（明确告诉的，不是猜的）", d.IsDango && d.PetID == null);
        var photos = stage.Actors.Where(x => x.PetID != null).ToList();
        r.Check("照片桌宠没有被换成团子", photos.All(x => !x.IsDango), $"{photos.Count} 只照片桌宠");

        // 六套造型：换上、存进设置、头像跟着换
        var heads = new List<object?>();
        foreach (var style in DangoStyles)
        {
            app.SetStyle(TuftyApp.DefaultPetID, style);
            Here(d);
            d.Force(PetMode.Idle, 30);
            yield return Sleep(0.5);
            var info = app.PetInfos().First(i => i.Id == TuftyApp.DefaultPetID);
            heads.Add(info.Head);
            r.Check($"换成「{(style == PetStyle.Hoodie ? "卫衣" : style.RawValue)}」：桌面上换了、存进设置、面板里显示这套",
                d.Style == style && d.IsDango && app.Store.LoadSettings().DefaultPetStyle == style && info.Style == style.RawValue);
            Shot($"团子-{style.RawValue}", [d]);
        }
        r.Check("六套造型的头像各不一样（托盘、我的桌宠、聊天跟着换）", heads.Distinct().Count() == DangoStyles.Length && heads.All(h => h != null));
        r.Check("换回来用的是同一张头像（缓存了，不重画）", ReferenceEquals(Head(PetStyle.Hoodie), Head(PetStyle.Hoodie)));

        // 表情跟着真的状态走（大脑真的进了这个状态，眨眼的那几帧不算）
        app.SetStyle(TuftyApp.DefaultPetID, PetStyle.Hoodie);
        foreach (var x in Face(d, "睡着：闭眼", () => d.Force(PetMode.Sleeping, 30), DangoFace.Asleep)) yield return x;
        foreach (var x in Face(d, "开心：先眨单眼", () => d.Force(PetMode.Happy, 3), DangoFace.Wink)) yield return x;
        foreach (var x in Face(d, "开心久一点：得意", () => { }, DangoFace.Proud, 2.5)) yield return x;
        foreach (var x in Face(d, "吃东西：嚼", () => d.Force(PetMode.Eating, 3), DangoFace.Chewing)) yield return x;
        foreach (var x in Face(d, "伸懒腰：犯困 → 眯眼笑", () => d.Force(PetMode.Stretching, 3), DangoFace.Laugh, 2)) yield return x;
        foreach (var x in Face(d, "坐着：好奇", () => d.Force(PetMode.Sitting, 30), DangoFace.Curious)) yield return x;
        foreach (var x in Face(d, "说话：张嘴", () => { d.Force(PetMode.Idle, 30); d.Say("团子测试"); }, DangoFace.Speaking)) yield return x;
        double hunger = d.Stats.Hunger;
        foreach (var x in Face(d, "饿了：委屈", () => { d.Force(PetMode.Idle, 30); d.Stats.Hunger = 10; }, DangoFace.Sad)) yield return x;
        d.Stats.Hunger = hunger;
        d.Force(PetMode.Idle, 30);
        yield return Sleep(0.3);

        // 换来换去不攒东西：六套各换 5 轮，句柄数和内存不该一直涨
        long before = Process.GetCurrentProcess().HandleCount;
        GC.Collect(); GC.WaitForPendingFinalizers();
        long mem0 = GC.GetTotalMemory(true);
        for (int round = 0; round < 5; round++)
            foreach (var style in DangoStyles)
            {
                app.SetStyle(TuftyApp.DefaultPetID, style);
                yield return Sleep(0.05);
            }
        GC.Collect(); GC.WaitForPendingFinalizers();
        long mem1 = GC.GetTotalMemory(true);
        long after = Process.GetCurrentProcess().HandleCount;
        r.Check("连续换 30 次造型：句柄、托管内存不攒", after - before < 40 && mem1 - mem0 < 8_000_000, $"句柄 {before}→{after}，托管内存 {mem0 / 1e6:0.0}→{mem1 / 1e6:0.0} MB");

        // 最后换成橘猫留着：下次自测开出来应该还是橘猫（重启恢复）
        app.SetStyle(TuftyApp.DefaultPetID, PetStyle.Cat);
        File.WriteAllText(marker, PetStyle.Cat.RawValue);
        r.Note("默认团子最后换成了橘猫：下次自测开头会检查开出来是不是还是橘猫");
        if (added) stage.Remove(d);
    }

    object? Head(PetStyle s)
    {
        app.SetStyle(TuftyApp.DefaultPetID, s);
        return app.PetInfos().First(i => i.Id == TuftyApp.DefaultPetID).Head;
    }

    /// 摆个状态，等几秒里出现这种表情（眨眼、说话的口型会插进来，所以是「出现过」）
    IEnumerable<Pause> Face(PetActor d, string what, Action set, DangoFace want, double seconds = 1.5)
    {
        Here(d);
        set();
        var seen = new HashSet<DangoFace>();
        yield return Until(seconds, () => { if (d.DangoFaceShown is { } f) seen.Add(f); return seen.Contains(want); });
        r.Check($"表情 · {what}", seen.Contains(want), $"看到 {string.Join("、", seen)}");
    }

    IEnumerable<Pause> LaunchSection()
    {
        r.Section("又双击了一次、开机启动（不再像打不开）");
        string? exe = Environment.ProcessPath;
        if (exe == null || !File.Exists(exe)) { r.Note("找不到自己的 exe：这一节跳过"); yield break; }

        // ① 已经开着、桌宠全藏着，又双击了一次：开着的那个叫出桌宠、打开托盘面板；第二个自己退出，不留下
        app.Panel.Close();
        app.SetPetsHidden(true);
        int asked = app.ShowRequests;
        var dup = Start(exe, app.Store.Root);
        yield return Until(10, () => dup.HasExited && app.ShowRequests > asked);
        r.Check("又双击一次：第二个没开起来，交给开着的那个就退出了", dup.HasExited && dup.ExitCode == 0, dup.HasExited ? $"退出码 {dup.ExitCode}" : "还没退出");
        yield return Sleep(0.4);
        r.Check("开着的那个：桌宠全叫出来了，托盘面板打开了", !stage.IsConcealed && app.Panel.IsShown && !app.Settings.PetsHidden);
        r.Check("托盘图标跟着变回不透明", !app.Tray.Dimmed);
        Finish(dup);
        app.Panel.Close();

        // ② 开机启动撞上已经开着的：什么都不做，不把藏着的叫出来
        app.SetPetsHidden(true);
        r.Check("隐藏时托盘图标变淡、提示写着藏起来了", app.Tray.Dimmed && app.Tray.Tooltip != "Tufty");
        asked = app.ShowRequests;
        var login = Start(exe, app.Store.Root, LaunchRules.AutostartFlag);
        yield return Until(10, () => login.HasExited);
        yield return Sleep(0.5);
        r.Check("开机启动又开一次：直接退出，不打扰（还藏着）", login.HasExited && login.ExitCode == 3 && app.ShowRequests == asked && stage.IsConcealed);
        Finish(login);

        // ③ 藏着的时候副屏拔掉了（桌宠还在已经不存在的地方）：叫出来时先回到看得见的屏幕上
        var a = stage.Actors.FirstOrDefault(x => !x.IsFollowing);
        if (a != null)
        {
            var far = new Vec(Main.Frame.MaxX + 20000, Main.Visible.MinY + 50);
            a.Recall(far);
            app.SetPetsHidden(false);
            yield return Sleep(0.5);
            var screens = app.Desk.Screens.Select(s => s.Visible).ToList();
            bool visible = screens.Any(s => a.WindowFrame.MinX < s.MaxX && a.WindowFrame.MaxX > s.MinX && a.WindowFrame.MinY < s.MaxY && a.WindowFrame.MaxY > s.MinY);
            r.Check("叫出来时，留在不存在的屏幕上的那只回到了看得见的地方", visible, $"脚 {a.Feet}");
        }
        else app.SetPetsHidden(false);

        // ④ 没藏，但全都躲在屏幕边上（也几乎看不见）：又双击一次，一起出来（和 Mac restoreFromAppIcon 一样）
        app.Panel.Close();
        // 刚叫出来的会从上面掉下来；掉着的不听「躲到边上」，先等都落地
        yield return Until(8, () => stage.DeskActors.All(p => p.Mode is not (PetMode.Falling or PetMode.Dragging)));
        // 走到屏幕边上再躲：宽屏上从中间走过去要二十来秒。路上被打断（比如你的鼠标碰到它）会停下，没在躲的就再叫一次
        double walk = stage.DeskActors.Max(p => Math.Min(p.Feet.X - Main.Visible.MinX, Main.Visible.MaxX - p.Feet.X));
        double until = app.Now + 15 + walk / (35 * Px);
        while (app.Now < until && !stage.DeskActors.All(p => p.Mode == PetMode.Docked))
        {
            stage.SetAllDocked(true);
            yield return Sleep(2);
        }
        bool docked = stage.AllHidden;
        asked = app.ShowRequests;
        var again = Start(exe, app.Store.Root);
        yield return Until(10, () => again.HasExited && app.ShowRequests > asked);
        yield return Sleep(0.5);
        r.Check("全躲在边上时又双击：一起出来，面板打开", docked && !stage.AllHidden && app.Panel.IsShown, docked ? "" : "没能全躲到边上：" + string.Join(" ", stage.DeskActors.Select(p => p.Mode)));
        Finish(again);
        app.Panel.Close();
        stage.SetAllDocked(false);       // 不管成没成，都出来（后面的检查要看得见它们）

        // ⑤ 另开两份临时数据（各自只开一个）：上次全藏着。自己双击 → 叫出来；开机启动 → 还藏着
        foreach (var (name, args, wantShown) in new[] { ("双击", Array.Empty<string>(), true), ("开机启动", new[] { LaunchRules.AutostartFlag }, false) })
        {
            string dir = Path.Combine(outDir, $"launch-{(wantShown ? "normal" : "login")}");
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            Directory.CreateDirectory(dir);
            var prepared = new PetStore(dir);
            prepared.SaveSettings(new AppSettings { PetsHidden = true, Onboarded = true });
            // 顺便放一只「换素材换到一半断电」的：原来那份挪开了，pets 里没有它
            using var art = Face(SKColors.SkyBlue);
            var lost = prepared.CreatePet("断电", PetStyle.Hoodie, new PetAssets(art, art, new Rgb(0.2, 0.2, 0.3), new Rgb(0.8, 0.6, 0.5), false), PhotoCutter.Version, null);
            Directory.Move(Path.Combine(dir, "pets", PetStore.Name(lost.Id)), Path.Combine(dir, ".replaced-selftest"));
            bool wasLost = prepared.Profile(lost.Id) == null;
            var p = Start(exe, dir, args);
            bool? shown = null;
            yield return Until(15, () =>
            {
                if (p.HasExited) return true;
                try { shown = !new PetStore(dir).LoadSettings().PetsHidden; } catch (IOException) { }
                return shown == true;
            });
            if (!wantShown) yield return Sleep(4);       // 开机启动：多等一会儿，确认一直藏着
            try { shown = !new PetStore(dir).LoadSettings().PetsHidden; } catch (IOException) { }
            r.Check($"上次全藏着，{name}打开：{(wantShown ? "桌宠叫出来（不然像打不开）" : "沿用隐藏，不打扰")}",
                !p.HasExited && shown == wantShown, p.HasExited ? $"提前退出了（{p.ExitCode}）" : $"现在 {(shown == true ? "露着" : "藏着")}");
            r.Check($"{name}打开：换素材中断的桌宠找回来了", wasLost && prepared.Profile(lost.Id)?.Name == "断电"
                && Directory.GetDirectories(dir, ".replaced-*").Length == 0);
            Finish(p);
        }
    }

    /// 用一份数据开一个 Tufty（自测自己开的，测完自己结束）
    static Process Start(string exe, string dataDir, params string[] args)
    {
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var x in args) psi.ArgumentList.Add(x);
        psi.Environment[PetStore.DataDirVariable] = dataDir;
        return Process.Start(psi)!;
    }

    static void Finish(Process p)
    {
        try { if (!p.HasExited) { p.Kill(); p.WaitForExit(5000); } }
        catch (InvalidOperationException) { }
        p.Dispose();
    }
}
