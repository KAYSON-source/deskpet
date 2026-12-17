using Tufty.Core;
using Tufty.Stage.Interop;
using Tufty.UI;

namespace Tufty.App;

/// `Tufty --self-test-onboarding --photo <照片>`：照着 Mac 版 SelfTestOnboarding.swift 翻的。
/// 要在空的数据副本上跑：第一次打开自己弹出介绍 → 翻页 → 跳过 → 菜单里再打开 → 点 × / Esc 也是跳过 →
/// 设置页「再看一遍」→ 选照片 → 新建向导 → 做好第一只、团子让位。不发假的鼠标键盘，只截 Tufty 自己的窗口
sealed class OnboardingSelfTest(TuftyApp app, string outDir, string? photo) : SelfTestScript(app, outDir, "Tufty 新手介绍自测（--self-test-onboarding）", 240)
{
    AppSettings Saved() => app.Store.LoadSettings();

    void SavePng(System.Windows.Media.Imaging.BitmapSource? bmp, string name)
    {
        if (bmp == null) return;
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
        using var f = File.Create(Path.Combine(outDir, $"{name}.png"));
        enc.Save(f);
    }

    protected override IEnumerable<Pause> Script()
    {
        r.Section("第一次打开");
        yield return Sleep(0.8);
        r.Check("数据是空的（这个自测要用空目录）", app.Store.ListPets().Count == 0);
        var w = app.OnboardingWin;
        r.Check("介绍自己打开了", w is { IsShown: true });
        if (w == null) yield break;
        var m = w.Model;
        r.Check("没有抢焦点（测试副本）", Native.GetForegroundWindow() != w.Hwnd);
        r.Check("桌面上是默认团子，说了「嗨! 我是团子~」", app.Stage.Actors.Count == 1 && app.Stage.Actors[0].PetID == null
                && app.Stage.Actors[0].LastSaid == Text.One("app.say.launch.first_run"), app.Stage.Actors[0].LastSaid);
        r.Check("还没看完：先不记", !Saved().Onboarded);
        r.Check("第一页，有团子的全身照", m.Page == 0 && m.IsFirst && m.Mascot != null);
        r.Check("窗口里面正好 760×560", Math.Abs(w.Page.View.ActualWidth - 760) < 1 && Math.Abs(w.Page.View.ActualHeight - 560) < 1,
                $"{w.Page.View.ActualWidth:0}×{w.Page.View.ActualHeight:0}");
        yield return Sleep(0.9);                           // 等团子弹出来
        SavePng(w.Render(), "onboarding-1");

        r.Section("翻页");
        m.Next();
        r.Check("下一步 → 第二页", m.Page == 1 && !m.IsFirst && !m.IsLast);
        yield return Sleep(0.4);
        SavePng(w.Render(), "onboarding-2");
        w.Page.HandleKey(System.Windows.Input.Key.Right);
        r.Check("→ 键 → 第三页（最后一页）", m.Page == 2 && m.IsLast);
        yield return Sleep(0.4);
        SavePng(w.Render(), "onboarding-3");
        m.Next();
        r.Check("最后一页再按下一步：不会翻出去", m.Page == 2);
        w.Page.HandleKey(System.Windows.Input.Key.Left);
        r.Check("← 键 = 上一步", m.Page == 1);
        m.Go(99); int hi = m.Page; m.Go(-5);
        r.Check("跳页夹在范围里", hi == 2 && m.Page == 0);

        r.Section("跳过");
        m.Skip();
        yield return Sleep(0.3);
        r.Check("跳过：窗口关了", !w.IsShown && app.OnboardingWin == null);
        r.Check("记下来了，以后不再自动打开", Saved().Onboarded);
        r.Check("团子还在，告诉你以后去哪换", app.Stage.Actors.Count == 1 && app.Stage.Actors[0].PetID == null
                && app.Stage.Actors[0].LastSaid == Text.One("app.say.onboarding.skipped"), app.Stage.Actors[0].LastSaid);
        r.Check("下次启动不会再弹", !AppSettings.NeedsOnboarding(Saved(), app.Store.ListPets().Count));

        r.Section("再看一遍");
        r.Check("托盘菜单里有「新手介绍…」「关于 Tufty」", app.TrayMenu().Any(i => i.Id == (int)TuftyApp.Cmd.Onboarding) && app.TrayMenu().Any(i => i.Id == (int)TuftyApp.Cmd.About));
        app.Run(TuftyApp.Cmd.Onboarding);
        yield return Sleep(0.3);
        var w2 = app.OnboardingWin;
        r.Check("又打开了，从第一页开始", w2 is { IsShown: true } && w2.Model.Page == 0 && w2 != w);
        if (w2 == null) yield break;
        app.Run(TuftyApp.Cmd.Onboarding);
        r.Check("再点一次不会开第二个", app.OnboardingWin == w2);
        w2.CloseButton();
        yield return Sleep(0.3);
        r.Check("点 × = 跳过：关了", !w2.IsShown && app.OnboardingWin == null);
        app.SettingsModel.Perform?.Invoke(new SettingsAction.ShowOnboarding());
        yield return Sleep(0.3);
        var w3 = app.OnboardingWin;
        r.Check("设置页的「再看一遍」", w3 is { IsShown: true });
        if (w3 == null) yield break;
        w3.Page.HandleKey(System.Windows.Input.Key.Escape);
        yield return Sleep(0.3);
        r.Check("Esc = 跳过：关了", !w3.IsShown && app.OnboardingWin == null);

        r.Section("关于");
        app.Run(TuftyApp.Cmd.About);
        yield return Sleep(0.4);
        r.Check("「关于 Tufty」打开了，不抢焦点", app.AboutWin.IsShown && Native.GetForegroundWindow() != app.AboutWin.Hwnd);
        SavePng(app.AboutWin.Render(), "about");
        nint ah = app.AboutWin.Hwnd;
        app.Run(TuftyApp.Cmd.About);
        r.Check("再点还是同一个窗口", app.AboutWin.Hwnd == ah);
        app.AboutWin.Close();
        yield return Sleep(0.2);
        r.Check("关了", !app.AboutWin.IsShown);

        r.Section("选好照片 → 做第一只");
        if (photo == null || !File.Exists(photo)) { r.Check("有测试照片（--photo）", false); yield break; }
        app.ShowOnboarding();
        yield return Sleep(0.3);
        var w4 = app.OnboardingWin;
        if (w4 == null) { r.Check("打开", false); yield break; }
        w4.Model.Go(2);
        w4.Model.Choose(photo);                            // 和拖进来、对话框里选好一样
        yield return Sleep(0.3);
        r.Check("选好照片：介绍关了", !w4.IsShown && app.OnboardingWin == null);
        var cw = app.CreateWin;
        r.Check("新建向导打开了，照片已经在抠", cw is { IsShown: true } && (cw.Model.Analyzing || cw.Model.Editor != null));
        if (cw == null) yield break;
        var cm = cw.Model;
        yield return Until(60, () => !cm.Analyzing);
        r.Check("抠好直接到「修图」", cm.Step == CreateStep.TouchUp, $"{cm.Step} {cm.Error}");
        // 修图 → 头部 → 造型 → 名字和性格 → 完成（每步都用默认的）
        cm.Next();
        yield return Until(30, () => !cm.Rendering);
        for (int i = 0; i < cm.Steps.Count && app.CreateWin != null; i++)
        {
            cm.Next();
            yield return Until(5, () => !cm.Rendering);
        }
        yield return Until(30, () => app.CreateWin == null);
        var pets = app.Store.ListPets();
        r.Check("做好了第一只", pets.Count == 1, $"{pets.Count}");
        r.Check("团子让位：桌面上是新的那只", app.Stage.Actors.Count == 1 && app.Stage.Actors[0].PetID == pets.FirstOrDefault()?.Id);
        r.Check("以后启动不会再弹介绍", !AppSettings.NeedsOnboarding(Saved(), pets.Count) && Saved().Onboarded);
    }
}
