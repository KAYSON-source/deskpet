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
    /// 每只各自在回的那句（Mac 审计加的：一只一次只回一句，几只可以同时聊）。默认团子用 DefaultPetID
    readonly Dictionary<Guid, CancellationTokenSource> chatTasks = [];
    static Guid ChatKey(PetActor a) => a.PetID ?? DefaultPetID;
    /// 自测：还有几只在回
    public int ChatsInFlight => chatTasks.Count;
    double lastChatIdleCheck;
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
        var m = new ChatModel { PetName = a.Name, Head = HeadOf(a.PetID, a.Head), Waiting = chatTasks.ContainsKey(ChatKey(a)) };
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
        lastChatIdleCheck = Now;
    }

    /// 跟着它（被拖走、掉下来）；它被收起、藏起来就关掉；你离开电脑一阵了也收起
    void ChatTick(double now)
    {
        if (ChatWin is not { } w) return;
        if (ChatPet is not { } a || a.IsConcealed || !Stage.Actors.Contains(a)) { CloseChat(); return; }
        // 只限频系统空闲查询。位置必须与本帧舞台同步，包括下落和跟班。
        if (now - lastChatIdleCheck >= 0.1)
        {
            lastChatIdleCheck = now;
            if (!w.Model.Waiting && ChatIdleSeconds() > ChatAwayAfter) { CloseChat(); return; }
        }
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
        m.Note = Text.One("app.chat.note.error", ("原因", e.Why.TrimEnd('。', '.', '！', '!')));   // 后面自己接句号
        m.NoteAction = e.Kind is VoiceErrorKind.NoKey or VoiceErrorKind.BadKey or VoiceErrorKind.NoCredit or VoiceErrorKind.Unavailable
            ? Text.One("app.chat.note.go_settings") : null;
    }

    /// 你说了一句：记下来，让它回
    public void SendChat(string raw, PetActor a)
    {
        if (ChatLog.Clean(raw) is not { } text) return;
        var key = ChatKey(a);
        if (chatTasks.ContainsKey(key)) return;   // 上一句还没回完
        var now = DateTimeOffset.Now;
        if (ChatPet == a && ChatWin?.Model is { } cm) cm.Waiting = true;
        var cts = new CancellationTokenSource();
        chatTasks[key] = cts;

        var log = Store.LoadChat(a.PetID);
        var history = log.Recent(now);
        var system = VoiceSystem(a);
        var turns = VoicePrompt.Chat(history, text, VoiceToday(now));
        var (req, err) = Settings.Voice.On ? ReserveVoice(Bytes(system, turns)) : (null, null);
        if (req == null)
        {
            // 用内置台词：想一下再回（预估会超上限这种，输入框下面说一声）
            if (err != null && ChatPet == a) ChatNote(err);
            a.Say("…", 3, flavored: false);
            _ = Fallback();
            return;
        }

        // 只记真的发给模型的话：没开「会说话」、用内置台词回的那些不记，以后打开了也不会被一起发出去
        log.Add(ChatWho.You, text, now);
        try { Store.SaveChat(a.PetID, log); } catch (Exception) { }
        LastChatTurns = turns;
        a.Say("…", 60, flavored: false);
        _ = Stream();

        async Task Fallback()
        {
            try
            {
                await Task.Delay(Random.Shared.Next(500, 900), cts.Token);
                FallbackReply(text, a);
            }
            catch (OperationCanceledException) { }
            finally { FinishChat(key, cts); }
        }

        async Task Stream()
        {
            // 一边从模型那里收（用量随收随记），一边一个字一个字地显示：
            // 显示慢，收得快；中途取消时，已经收到的用量照样记账（Mac 审计：已经花掉的钱要算）
            var queue = System.Threading.Channels.Channel.CreateUnbounded<string>();
            var used = new VoiceUsage();
            var receive = Receive();
            var shown = new System.Text.StringBuilder();
            try
            {
                await foreach (var piece in queue.Reader.ReadAllAsync(cts.Token))
                    foreach (var ch in FakeVoiceEngine.Graphemes(piece))
                    {
                        cts.Token.ThrowIfCancellationRequested();
                        shown.Append(ch);
                        a.Say(VoicePrompt.Tidy(shown.ToString()), 60, flavored: false);
                        await Task.Delay(35, cts.Token);
                    }
                await receive;   // 出错在这里抛出来
                if (cts.IsCancellationRequested) return;
                var reply = VoicePrompt.Tidy(shown.ToString());
                a.Say(reply, Math.Min(14, 3 + 0.2 * SwiftText.Count(reply)), flavored: false);
                var l = Store.LoadChat(a.PetID);
                l.Add(ChatWho.Pet, reply, DateTimeOffset.Now);
                try { Store.SaveChat(a.PetID, l); } catch (Exception) { }
                LastChatFallback = false;
                if (ChatPet == a) ChatNote();
            }
            catch (Exception ex)
            {
                if (cts.IsCancellationRequested) return;
                var e = ex as VoiceError ?? VoiceError.Server(0, ex.Message);
                FallbackReply(text, a);            // 说了一半的不算，换内置台词
                if (ChatPet == a) ChatNote(e);
            }
            finally
            {
                try { await receive; } catch (Exception) { }
                SettleVoice(req, used);
                FinishChat(key, cts);
                RefreshSettings();
            }

            async Task Receive()
            {
                try
                {
                    await foreach (var ev in req.Engine.Reply(system, turns, cts.Token))
                        switch (ev)
                        {
                            case VoiceEvent.Usage u: used += u.Value; break;
                            case VoiceEvent.Text t: queue.Writer.TryWrite(t.Value); break;
                        }
                    queue.Writer.TryComplete();
                }
                catch (Exception ex) { queue.Writer.TryComplete(ex is OperationCanceledException ? null : ex); throw; }
            }
        }
    }

    /// 这只回完了（或者取消了）：输入框不再转圈
    void FinishChat(Guid key, CancellationTokenSource cts)
    {
        if (chatTasks.TryGetValue(key, out var cur) && cur == cts) chatTasks.Remove(key);
        if (ChatPet is { } p && ChatKey(p) == key && ChatWin?.Model is { } m) m.Waiting = false;
    }

    /// 停掉在回的（清空聊天记录、删掉这只、退出时）
    void CancelChats(Guid? only = null)
    {
        foreach (var (k, c) in chatTasks.ToList())
            if (only == null || k == only) { c.Cancel(); chatTasks.Remove(k); }
        if (ChatWin?.Model is { } m && (only == null || (ChatPet is { } p && ChatKey(p) == only))) m.Waiting = false;
    }

    /// 内置台词回一句（带人设的称呼、口头禅）。不记进聊天记录：下次不让模型接着这种话说
    void FallbackReply(string text, PetActor a)
    {
        a.Say(ChatFallback.Reply(text, a.Personality, new PetRandom()), 4);
        LastChatFallback = true;
    }
}
