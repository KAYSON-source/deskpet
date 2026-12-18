using Tufty.Core;
using Tufty.Stage;
using Tufty.UI;

namespace Tufty.App;

// 会说话（W7.3）的自测：只在数据副本上跑，一律用假模型（不联网、不花钱），Key 只放在内存里。
// 不模拟键盘：输入框里的字直接填进它的状态，聊天框只显示、不抢焦点
sealed partial class ActionsSelfTest
{
    /// 只画「会说话」那一块：整页画好，再把这一块裁出来（单画一块会画在它在整页里的位置上，图是空的）
    void VoiceShot(string name, SettingsPage? page = null)
    {
        page ??= new SettingsPage(app.SettingsModel);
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
        v.UpdateLayout();
        if (page.VoiceSectionView is not { } sec || SettingsWindow.RenderView(v) is not { } whole) return;
        var at = sec.TransformToAncestor(v).Transform(new System.Windows.Point(0, 0));
        int x = (int)Math.Max(0, (at.X - 12) * 2), y = (int)Math.Max(0, (at.Y - 12) * 2);
        int w = Math.Min(whole.PixelWidth - x, (int)((sec.ActualWidth + 24) * 2)), h = Math.Min(whole.PixelHeight - y, (int)((sec.ActualHeight + 24) * 2));
        SavePng(new System.Windows.Media.Imaging.CroppedBitmap(whole, new System.Windows.Int32Rect(x, y, w, h)), name);
    }

    IEnumerable<Pause> VoiceSection()
    {
        r.Section("会说话");
        var a = stage.Actors.FirstOrDefault(x => !x.IsHidden) ?? stage.Actors[0];
        foreach (var p in stage.Actors) { if (p.IsHidden) p.ToggleHide(); Here(p); }
        app.CloseChat();
        app.BooksAuto = false;      // 只写点了「现在重写」的，免得后台自己写打乱检查
        r.Check("测试副本：Key 只放在内存里", app.VoiceKeys is MemoryKeyStore);
        r.Check("默认关着", !app.Settings.Voice.On);
        app.RefreshSettings(force: true);
        r.Check("关着：设置页只有开关", !app.SettingsModel.State.Voice.On);
        VoiceShot("会说话-关着");

        // 开：测试副本里本机模型那一项还在（真的电脑上会直接换成 Claude）
        app.PerformSetting(new SettingsAction.SetVoiceOn(true));
        var v = app.SettingsModel.State.Voice;
        r.Check("打开了、记下来", v.On && app.Store.LoadSettings().Voice.On);
        r.Check("本机模型：说明为什么用不了", !v.LocalOK && v.LocalWhy.Contains("Copilot+"), v.LocalWhy);
        VoiceShot("会说话-本机模型");

        // 换成 Claude：还没填 Key
        app.PerformSetting(new SettingsAction.SetVoiceEngine(VoiceEngineKind.Claude));
        app.PerformSetting(new SettingsAction.TryVoice());
        v = app.SettingsModel.State.Voice;
        r.Check("没填 Key 就试：告诉你先填", v.TryResult is { Ok: false } t0 && t0.Text == Text.One("engine.error.no_key"), v.TryResult?.Text ?? "");
        VoiceShot("会说话-没填Key");
        app.PerformSetting(new SettingsAction.SaveVoiceKey("不是钥匙"));
        r.Check("不像 Key 的不收", app.VoiceKeys.Read() == null && app.SettingsModel.State.Voice.KeyNote == Text.One("app.voice.key.not_a_key"));
        app.PerformSetting(new SettingsAction.SaveVoiceKey("  sk-ant-api03-selftest-only-not-real\n-1a2b "));
        v = app.SettingsModel.State.Voice;
        r.Check("存好了：只露头尾、不进设置文件", v.KeyMasked == "sk-ant-…1a2b" && v.KeyNote == null
            && !File.ReadAllText(Path.Combine(app.Store.Root, "settings.json")).Contains("selftest"), v.KeyMasked ?? "");

        // 试一试（假模型）：回一句、记账
        int before = app.Settings.VoiceSpend.RequestsToday(DateTimeOffset.Now);
        app.PerformSetting(new SettingsAction.TryVoice());
        r.Check("试一试：在等", app.SettingsModel.State.Voice.Trying);
        yield return Until(10, () => !app.SettingsModel.State.Voice.Trying);
        v = app.SettingsModel.State.Voice;
        r.Check("试一试：通了，告诉你多久、多少 token、多少钱", ok && v.TryResult is { Ok: true } t1 && t1.Text.Contains("（假模型）收到")
            && t1.Detail.Contains(Text.One("app.voice.engine.fake")) && t1.Detail.Contains("token"), v.TryResult?.Detail ?? "");
        r.Check("记账了（测试副本只记不花）", app.Settings.VoiceSpend.RequestsToday(DateTimeOffset.Now) == before + 1);
        r.Check("桌宠头上说了这句", a.RecentSaid.Any(x => x.Contains("（假模型）收到")), a.LastSaid);
        foreach (var pause in CheckAwayDuringReply(a)) yield return pause;
        app.PerformSetting(new SettingsAction.ToggleVoicePreview());
        v = app.SettingsModel.State.Voice;
        r.Check("看看会发什么：发给谁、人设、聊天，没有照片", v.Preview is { } pv && pv.Contains("claude-") == false && pv.Contains("Claude")
            && pv.Contains(Text.One("prompt.chat.try")) && !pv.Contains("base64"), v.Preview?[..Math.Min(60, v.Preview.Length)] ?? "");
        VoiceShot("会说话-试一试和预览");
        app.PerformSetting(new SettingsAction.ToggleVoicePreview());

        // 出错：试一试说明原因和下一步
        app.VoiceFakeFailure = new VoiceError(VoiceErrorKind.Offline);
        app.PerformSetting(new SettingsAction.TryVoice());
        yield return Until(5, () => !app.SettingsModel.State.Voice.Trying);
        v = app.SettingsModel.State.Voice;
        r.Check("没网：说连不上、联网后再试", v.TryResult is { Ok: false } t2 && t2.Text == Text.One("engine.error.offline") && t2.Detail == Text.One("app.voice.hint.offline"));
        app.VoiceFakeFailure = null;

        // 台词本：现在重写（假模型写一本）
        app.PerformSetting(new SettingsAction.RewriteBooks());
        // 设置窗口没开时设置页的状态不自己刷新：每次看之前先刷一下
        yield return Until(20, () => { app.RefreshSettings(force: true); return !app.BookBusy && app.SettingsModel.State.Voice.Books.All(b => !b.Writing && (b.Count > 0 || b.Failed != null)); });
        app.RefreshSettings(force: true);
        v = app.SettingsModel.State.Voice;
        r.Check("每只都写好了一本", ok && v.Books.Count == stage.Actors.Count && v.Books.All(b => b.Count > 0 && b.Usable && b.Failed == null),
            $"等到了={ok} 桌面上 {stage.Actors.Count} 只：" + string.Join("；", v.Books.Select(b => $"{b.Name} {b.Count} 能用={b.Usable} {b.Failed}")));
        r.Check("写好的装到桌宠身上、存下来", stage.Actors.All(x => x.LineBook != null) && app.Store.LoadBook(a.PetID) != null);
        r.Check("给你看几句（占位符换成例子）", v.Books[0].Sample.Count > 0 && !v.Books[0].Sample.Any(s => s.Contains('{')), string.Join(" ", v.Books[0].Sample));
        VoiceShot("会说话-台词本");

        // 聊天：打开（右键菜单那一项）、发一句、它一个字一个字地回
        int chats = app.Store.LoadChat(a.PetID).Count;
        r.Check("右键菜单有「跟它说话…」", app.PetMenu(a).Any(i => i.Text == Text.One("menu.pet.chat")));
        app.RunPet(a, (int)TuftyApp.PetCmd.Chat);
        yield return Sleep(0.4);
        var w = app.ChatWin;
        r.Check("聊天框出来了（不抢焦点）", w is { IsShown: true, IsActive: false } && app.ChatPet == a && a.Chatting);
        r.Check("开着「会说话」：下面没有小字", w?.Model.Note == null);
        var body = a.BodyFrame;
        var px = w?.Pixels ?? default;
        r.Check("在它身边、对着身子中间", w != null && Math.Abs((px.Top + px.Height / 2) - (-body.MidY)) < 2
            && (Math.Abs(px.Left + TuftyChatPad - (body.MaxX + 4 * Px)) < 2 || Math.Abs(px.Right - TuftyChatPad - (body.MinX - 4 * Px)) < 2), $"{px} / {body}");
        if (w != null)
        {
            w.Model.Text = "今天好累\n在吗";
            SavePng(w.Render(), "聊天-打了字");
            w.Model.Send();
        }
        r.Check("发出去了：在等它回", w?.Model.Waiting == true && w.Model.Text == "");
        yield return Sleep(0.15);
        SavePng(w?.Render(), "聊天-等它回");
        yield return Until(15, () => w?.Model.Waiting == false);
        r.Check("它回了（假模型），一个字一个字地出来的", ok && a.LastSaid == VoicePrompt.Tidy("（假模型）收到：在吗") && !app.LastChatFallback, a.LastSaid);
        r.Check("聊天记录多了两句（你的、它的）", app.Store.LoadChat(a.PetID).Count == chats + 2);
        r.Check("发出去的只有最近的聊天和今天的时间", app.LastChatTurns is { } turns && turns[^1].Text.Contains("在吗") && turns.All(x => !x.Text.Contains("base64")));
        Shot("聊天-回答", [a]);

        // 出错：用内置台词回，小字说明原因
        app.VoiceFakeFailure = new VoiceError(VoiceErrorKind.BadKey);
        w?.Model.Text = "还在吗";
        w?.Model.Send();
        yield return Until(5, () => w?.Model.Waiting == false);
        r.Check("Key 不对：用内置台词回", ok && app.LastChatFallback);
        r.Check("小字说明原因，带「去设置」", w?.Model.Note?.Contains(Text.One("engine.error.bad_key")) == true && w.Model.NoteAction == Text.One("app.chat.note.go_settings"), w?.Model.Note ?? "");
        SavePng(w?.Render(), "聊天-出错");
        app.VoiceFakeFailure = null;

        // 关掉「会说话」：小字说用内置台词；聊天不记
        app.PerformSetting(new SettingsAction.SetVoiceOn(false));
        r.Check("关掉：小字说现在用内置台词", w?.Model.Note == Text.One("app.chat.note.voice_off"));
        r.Check("关掉：桌宠不用台词本了", stage.Actors.All(x => x.LineBook == null));
        int n = app.Store.LoadChat(a.PetID).Count;
        w?.Model.Text = "晚安";
        w?.Model.Send();
        yield return Until(5, () => w?.Model.Waiting == false);
        r.Check("关着：内置台词回、不记进聊天记录", ok && app.LastChatFallback && app.Store.LoadChat(a.PetID).Count == n);
        SavePng(w?.Render(), "聊天-没开会说话");

        // 跟着它走；拖走了跟过去；离开电脑一阵收起
        a.Recall(new Vec(Main.Visible.MidX - 300 * Px, FloorY + 300 * Px));
        // 每次 AfterFrame 都核对锚点，避免只在落地后才检查而漏掉追帧延迟。
        int frames = 0, stale = 0;
        yield return Until(6, () =>
        {
            frames++;
            if (w == null || w.Anchor != a.BodyFrame) stale++;
            return w != null && OnFloor(a) && Math.Abs((w.Pixels.Top + w.Pixels.Height / 2) - (-a.BodyFrame.MidY)) < 3 * Px;
        });
        r.Check("召回过程聊天框使用当帧身体位置", frames > 0 && stale == 0, $"过期 {stale}/{frames}");
        r.Check("它动了：聊天框跟过去", ok, w == null ? "" : $"{w.Pixels} / {a.BodyFrame}");
        app.ChatIdleOverride = 999;
        yield return Until(2, () => app.ChatWin == null);
        r.Check("你离开电脑一阵：收起来", ok && !a.Chatting);
        app.ChatIdleOverride = 0;
        // Esc / 点别处都走 OnClose
        app.OpenChat(a);
        app.ChatWin?.Model.OnClose();
        r.Check("Esc / 点别处：收起", app.ChatWin == null);
        // 双击它也能打开
        stage.ChatOpener?.Invoke(a);
        r.Check("双击它：打开", app.ChatWin?.IsShown == true);
        app.CloseChat();

        // 三种语言的设置页
        app.PerformSetting(new SettingsAction.SetVoiceOn(true));
        var lang = Text.Language;
        foreach (var l in Text.All)
        {
            Text.Use(l);
            app.RefreshSettings(force: true);
            VoiceShot($"会说话-{l}");
        }
        Text.Use(lang);

        // 清空聊天记录（先问）
        app.RefreshSettings(force: true);
        var page = new SettingsPage(app.SettingsModel);
        page.AskClearChats();
        VoiceShot("会说话-问清空", page);
        app.PerformSetting(new SettingsAction.ClearChats());
        r.Check("清空：全部桌宠的聊天记录都没了", app.Store.ChatCount() == 0 && app.SettingsModel.State.Voice.ChatCount == 0);

        // 删 Key、关掉，还原
        app.PerformSetting(new SettingsAction.OpenClaudeConsole());
        r.Check("打开控制台（测试副本只记网址）", app.LastOpenedUrl == "https://console.anthropic.com/settings/keys");
        app.PerformSetting(new SettingsAction.DeleteVoiceKey());
        r.Check("删掉 Key", app.VoiceKeys.Read() == null && app.SettingsModel.State.Voice.KeyMasked == null);
        app.PerformSetting(new SettingsAction.SetVoiceOn(false));
        app.BooksAuto = true;
    }

    /// 聊天框四周阴影边（物理像素）
    double TuftyChatPad => ChatWindow.Pad * Px;
}
