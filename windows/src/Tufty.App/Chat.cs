using Tufty.Core;
using Tufty.Stage;
using Tufty.UI;

namespace Tufty.App;

// 跟它聊天（和 Mac 版 DeskPetApp/Chat.swift 一样）：右键「跟它说话…」或者双击它，身边冒出输入框；
// 它先冒「…」，回答一个字一个字地出现在头顶的气泡里。
// 没开「会说话」、没网、出错、到上限时用内置台词回你（输入框下面说明为什么）
sealed partial class TuftyApp
{
    /// 聊天框开着、你多久没碰键盘鼠标就收起（秒）
    const double ChatAwayAfter = 180;
    /// 开着的聊天框、在跟谁聊
    public ChatWindow? ChatWin { get; private set; }
    public PetActor? ChatPet { get; private set; }
    CancellationTokenSource? chatTask;
    double lastChatTick;
    /// 自测：假装多久没碰键盘鼠标了
    public double? ChatIdleOverride { get; set; }
    /// 自测：上次发出去的聊天（人设之外的那部分）
    public IReadOnlyList<VoiceTurn>? LastChatTurns { get; private set; }
    /// 自测：上一句是用内置台词回的
    public bool LastChatFallback { get; private set; }

    double ChatIdleSeconds() => ChatIdleOverride ?? WinRead.SecondsSinceInput();

    /// 它的身子在哪（跟班的话是鼠标边那只）
    Box ChatBody(PetActor a) => a.IsFollowing && Stage.Tagalong is { } t ? t.BodyRect : a.BodyFrame;

    /// 打开（或者换到）和这只的聊天
    public void OpenChat(PetActor a)
    {
        if (ChatPet == a && ChatWin is { IsShown: true }) return;
        CloseChat();
        if (a.IsConcealed || !Stage.Actors.Contains(a)) return;
        var m = new ChatModel { PetName = a.Name };
        m.OnSend = t => SendChat(t, a);
        m.OnClose = CloseChat;
        m.OnNoteAction = () =>
        {
            CloseChat();
            ShowSettings(focus: !PetStore.IsTestCopy);
            SettingsWin.Page.ScrollToVoice();
        };
        var w = new ChatWindow(m);
        ChatWin = w;
        ChatPet = a;
        ChatNote();
        a.Listen(true);
        w.Show(ChatBody(a), focus: !PetStore.IsTestCopy);
        lastChatTick = Now;
    }

    /// 跟着它（被拖走、掉下来）；它被收起、藏起来就关掉；你离开电脑一阵了也收起
    void ChatTick()
    {
        if (ChatWin is not { } w) return;
        if (ChatPet is not { } a || a.IsConcealed || !Stage.Actors.Contains(a)) { CloseChat(); return; }
        if (!w.Model.Waiting && ChatIdleSeconds() > ChatAwayAfter) { CloseChat(); return; }
        w.Follow(ChatBody(a));
    }

    /// 收起输入框（正在说的话照样说完）
    public void CloseChat()
    {
        var w = ChatWin;
        ChatWin = null;
        w?.Close();
        ChatPet?.Listen(false);
        ChatPet = null;
    }

    /// 输入框下面那行小字：现在会用什么回你
    void ChatNote(VoiceError? error = null)
    {
        if (ChatWin?.Model is not { } m) return;
        if (!Settings.Voice.On)
        {
            m.Note = Text.One("app.chat.note.voice_off");
            m.NoteAction = Text.One("app.chat.note.go_settings");
            return;
        }
        var e = error ?? PickVoice().Error;
        if (e == null) { m.Note = null; m.NoteAction = null; return; }
        m.Note = Text.One("app.chat.note.error", ("原因", e.Why));
        m.NoteAction = e.Kind is VoiceErrorKind.NoKey or VoiceErrorKind.BadKey or VoiceErrorKind.NoCredit or VoiceErrorKind.Unavailable
            ? Text.One("app.chat.note.go_settings") : null;
    }

    /// 你说了一句：记下来，让它回
    public void SendChat(string raw, PetActor a)
    {
        if (ChatLog.Clean(raw) is not { } text) return;
        var now = DateTimeOffset.Now;
        if (ChatWin?.Model is { } cm) cm.Waiting = true;
        chatTask?.Cancel();
        var cts = new CancellationTokenSource();
        chatTask = cts;

        var (engine, paid, _) = Settings.Voice.On ? PickVoice() : (null, null, null);
        if (engine == null)
        {
            // 用内置台词：想一下再回
            a.Say("…", 3, flavored: false);
            _ = Fallback();
            return;
        }

        // 只记真的发给模型的话：没开「会说话」、用内置台词回的那些不记，以后打开了也不会被一起发出去
        var log = Store.LoadChat(a.PetID);
        var history = log.Recent(now);
        log.Add(ChatWho.You, text, now);
        try { Store.SaveChat(a.PetID, log); } catch (Exception) { }
        var system = VoiceSystem(a);
        var turns = VoicePrompt.Chat(history, text, VoiceToday(now));
        LastChatTurns = turns;
        a.Say("…", 60, flavored: false);
        _ = Stream();

        async Task Fallback()
        {
            try { await Task.Delay(Random.Shared.Next(500, 900), cts.Token); } catch (OperationCanceledException) { return; }
            FallbackReply(text, a);
        }

        async Task Stream()
        {
            var shown = new System.Text.StringBuilder();
            var usage = new VoiceUsage();
            try
            {
                await foreach (var ev in engine.Reply(system, turns, cts.Token))
                {
                    switch (ev)
                    {
                        case VoiceEvent.Usage u: usage += u.Value; break;
                        case VoiceEvent.Text t:
                            // 一个字一个字地出来（模型一次给一小段，这里再拆开）
                            foreach (var ch in FakeVoiceEngine.Graphemes(t.Value))
                            {
                                if (cts.IsCancellationRequested) return;
                                shown.Append(ch);
                                a.Say(VoicePrompt.Tidy(shown.ToString()), 60, flavored: false);
                                await Task.Delay(35, cts.Token);
                            }
                            break;
                    }
                }
                if (cts.IsCancellationRequested) return;
                Charge(paid, usage);
                var reply = VoicePrompt.Tidy(shown.ToString());
                a.Say(reply, Math.Min(14, 3 + 0.2 * SwiftText.Count(reply)), flavored: false);
                var l = Store.LoadChat(a.PetID);
                l.Add(ChatWho.Pet, reply, DateTimeOffset.Now);
                try { Store.SaveChat(a.PetID, l); } catch (Exception) { }
                LastChatFallback = false;
                if (ChatWin?.Model is { } wm) wm.Waiting = false;
                if (ChatPet == a) ChatNote();
                RefreshSettings();
            }
            catch (Exception ex)
            {
                if (cts.IsCancellationRequested) return;
                Charge(paid, usage);
                var e = ex as VoiceError ?? VoiceError.Server(0, ex.Message);
                FallbackReply(text, a);            // 说了一半的不算，换内置台词
                if (ChatPet == a) ChatNote(e);
            }
        }
    }

    /// 内置台词回一句（带人设的称呼、口头禅）。不记进聊天记录：下次不让模型接着这种话说
    void FallbackReply(string text, PetActor a)
    {
        a.Say(ChatFallback.Reply(text, a.Personality, new PetRandom()), 4);
        LastChatFallback = true;
        if (ChatWin?.Model is { } m) m.Waiting = false;
    }
}
