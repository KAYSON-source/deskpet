using Tufty.Core;
using Tufty.UI;

namespace Tufty.App;

// Mac 审计（fix/tufty-audit）跟过来的几处，在 App 里真的走一遍（都在测试副本上，用假模型、不联网）
partial class ActionsSelfTest
{
    IEnumerable<Pause> AuditSection()
    {
        r.Section("Mac 审计跟过来的");
        var a = stage.Actors.FirstOrDefault(x => !x.IsHidden && x.PetID != null) ?? stage.Actors[0];

        // 1. 「演示一下」不记进今天的小事
        int before = app.Settings.Today.Count(DayTally.Kind.Downloaded, DateTimeOffset.Now);
        app.DemoLink(PetLink.Downloads);
        yield return Sleep(0.5);
        r.Check("演示「下载完叼文件」：不记进今天的小事", app.Settings.Today.Count(DayTally.Kind.Downloaded, DateTimeOffset.Now) == before,
            $"{before} → {app.Settings.Today.Count(DayTally.Kind.Downloaded, DateTimeOffset.Now)}");
        stage.Dispatch(new Happening.Downloaded("a.zip 等 3 个", Path.Combine(app.Store.Root, "a.zip"), 3), force: true);
        yield return Sleep(0.2);
        r.Check("真的一次下好 3 个：记 3 个", app.Settings.Today.Count(DayTally.Kind.Downloaded, DateTimeOffset.Now) == before + 3);

        r.Check("右键菜单有「分享…」", app.PetMenu(a).Any(i => i.Text == Text.One("menu.pet.share")));

        // 2. 可能超过每天上限的话先不发
        var v = app.Settings.Voice;
        var saved = (v.On, v.Engine, v.DailyCap);
        v.On = true; v.Engine = VoiceEngineKind.Claude;
        v.DailyCap = app.Settings.VoiceSpend.Today(DateTimeOffset.Now) + 0.0001;   // 还没到上限，但这一句可能超
        if (app.VoiceKeys.Masked() == null) app.VoiceKeys.Save("sk-ant-test-" + new string('x', 40));
        int logBefore = app.Store.LoadChat(a.PetID).Count;
        app.OpenChat(a);
        yield return Sleep(0.3);
        app.SendChat("今天好累", a);
        r.Check("预计会超过上限：不发，输入框下面说为什么", app.ChatWin?.Model.Note?.Contains("预计") == true, app.ChatWin?.Model.Note ?? "没有说明");
        r.Check("没发出去的不记进聊天记录", app.Store.LoadChat(a.PetID).Count == logBefore);
        yield return Until(3, () => app.ChatsInFlight == 0);
        r.Check("用内置台词回完了", ok && app.LastChatFallback);

        // 3. 清空聊天记录：在回的那句停下
        v.DailyCap = null;
        app.SendChat("在吗", a);
        r.Check("在回（假模型）", app.ChatsInFlight == 1 && app.ChatWin?.Model.Waiting == true);
        app.SendChat("又一句", a);
        r.Check("上一句还没回完：一只一次只回一句", app.ChatsInFlight == 1);
        app.SettingsModel.Send(new SettingsAction.ClearChats());
        r.Check("清空：在回的停下、输入框不转圈", app.ChatsInFlight == 0 && app.ChatWin?.Model.Waiting != true);
        r.Check("清空：都删掉了", app.LastClearChatFailures == 0 && app.Store.ChatCount() == 0);
        app.CloseChat();
        (v.On, v.Engine, v.DailyCap) = saved;
        app.SaveSettings();

        // 4. 人设编辑（详情里的「人设」）
        if (a.PetID is { } pid)
        {
            app.ShowPets(pid, focus: false);
            yield return Sleep(0.4);
            var ed = app.PetsWin.Page.Persona;
            r.Check("详情里有人设编辑", ed != null && ed.PetId == pid);
            if (ed != null)
            {
                r.Check("在桌面上：能「让它说一句」", ed.CanTry);
                ed.FillForTest(new PetPersona { Nickname = "老板", Catchphrases = ["绝了"], Style = "说话短", Relationship = "室友", Examples = ["你又熬夜？"] }, pendingPhrase: "冲鸭");
                yield return Sleep(0.3);
                var stored = app.Store.Profile(pid)?.Persona;
                r.Check("存进档案（没回车的那句口头禅也收进去）", stored != null && stored.Nickname == "老板" && stored.Catchphrases.SequenceEqual(["绝了", "冲鸭"])
                    && stored.Style == "说话短" && stored.Relationship == "室友" && stored.Examples.SequenceEqual(["你又熬夜？"]), stored?.ToJsonString() ?? "没存");
                r.Check("桌面上那只马上用上", a.Persona.Nickname == "老板" && a.Persona.Catchphrases.Count == 2);
                app.PetsModel.Perform(new PetAction.TryPersona(pid));
                r.Check("让它说一句：带上称呼或口头禅", a.LastSaid is { } said && (said.Contains("老板") || said.Contains("绝了")), a.LastSaid ?? "");
                SavePng(app.PetsWin.Render(), "pets-persona");
                app.PetsWin.Page.Rebuild();
                r.Check("每秒刷新：还是同一个编辑框（不冲掉输入）", ReferenceEquals(app.PetsWin.Page.Persona, ed));
                ed.FillForTest(new PetPersona { Nickname = "一二三四五六七八九十" });
                yield return Sleep(0.3);
                r.Check("称呼超过 8 个字截掉", app.Store.Profile(pid)?.Persona?.Nickname == "一二三四五六七八", app.Store.Profile(pid)?.Persona?.Nickname ?? "");
                ed.FillForTest(new PetPersona());
                yield return Sleep(0.3);
                r.Check("全部清空：档案里不留人设", app.Store.Profile(pid)?.Persona == null && a.Persona.IsEmpty);
                app.PetsModel.Open(null);
                yield return Sleep(0.2);
                r.Check("回到卡片墙：编辑框收起", app.PetsWin.Page.Persona == null);
            }
            app.PetsWin.Close();
        }

        // 5. 一次只导入一个桌宠包
        if (a.PetID is { } id && app.PackFile(id, "", false) is { } pack)
        {
            app.OpenPackFromOutside(pack);
            yield return Sleep(0.3);
            var pm = app.PetsModel;
            r.Check("打开一个桌宠包：问要不要导入", pm.Importing != null);
            app.OpenPackFromOutside(pack);
            r.Check("第一个还没导入就又开一个：说一声，不换掉", pm.Importing != null && pm.Notice?.Text == Text.One("app.share.one_at_a_time"), pm.Notice?.Text ?? "");
            pm.CancelImport();
            pm.SetNotice(null);
            app.PetsWin.Close();
        }
        else r.Check("做得出桌宠包", false);
        yield return Sleep(0.2);
    }
}
