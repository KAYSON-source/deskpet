using Tufty.Core;
using Tufty.Stage;
using Tufty.UI;

namespace Tufty.App;

// 会说话（和 Mac 版 DeskPetApp/Voice.swift 一样）：选哪张嘴、拼发出去的文字、记账、设置页的「试一试」「看看会发什么」。
// 测试副本一律用假模型（不联网、不花钱），Key 也只放在内存里
sealed partial class TuftyApp
{
    /// Claude 的 API Key：Windows 凭据管理器；测试副本放在内存里（不碰你的凭据）
    public readonly IKeyStore VoiceKeys = PetStore.IsTestCopy ? new MemoryKeyStore() : new CredentialKeyStore();
    /// 刚才存 Key 的结果（「看起来不像 API Key」）
    string? voiceKeyNote;
    bool voiceTrying;
    VoiceTry? voiceTry;
    bool voicePreviewShown;
    CancellationTokenSource? voiceTask;
    /// 自测：上次清空聊天记录时没删掉几处
    public int LastClearChatFailures { get; private set; }
    /// 自测：让假模型报这个错
    public VoiceError? VoiceFakeFailure { get; set; }
    /// 自测：上次「打开」的网址（测试副本不真的打开）
    public string? LastOpenedUrl;

    /// 「试一试」时替你说的那句
    static string VoiceTryMessage => Text.One("prompt.chat.try");

    /// 本机模型（Phi Silica）能不能用、为什么。只有带 NPU 的 Copilot+ 电脑上才有，Tufty 这一版还没接上
    public static (bool Ok, string Why) LocalVoice() => (false, Text.One("win.voice.local.unavailable"));

    /// 现在该用哪张嘴；用不了就说为什么。Paid = 要记账的 Claude 档位（本机模型免费）
    public (IVoiceEngine? Engine, ClaudeModel? Paid, VoiceError? Error) PickVoice()
    {
        var v = Settings.Voice;
        if (v.Engine == VoiceEngineKind.Claude)
        {
            if (VoiceKeys.Masked() == null) return (null, null, new VoiceError(VoiceErrorKind.NoKey));
            if (Settings.VoiceSpend.OverCap(v.DailyCap, DateTimeOffset.Now))
                return (null, null, VoiceError.Unavailable(Text.One("app.voice.over_cap", ("金额", VoiceLedger.Money(v.DailyCap ?? 0)))));
            if (PetStore.IsTestCopy) return (new FakeVoiceEngine(failWith: VoiceFakeFailure), v.Model, null);
            if (VoiceKeys.Read() is not { } key) return (null, null, new VoiceError(VoiceErrorKind.NoKey));
            return (new ClaudeVoiceEngine(key, v.Model), v.Model, null);
        }
        if (PetStore.IsTestCopy) return (new FakeVoiceEngine(failWith: VoiceFakeFailure), null, null);
        return (null, null, VoiceError.Unavailable(LocalVoice().Why));
    }

    /// 这只桌宠的人设和说话规则
    static string VoiceSystem(PetActor a) => VoicePrompt.System(a.Name, a.Personality, a.Persona);

    /// 「今天发生了什么」：只有时间和次数，没有内容
    List<string> VoiceToday(DateTimeOffset now)
    {
        var lang = Text.Language;
        var when = SwiftDate.Format(now, Text.One("prompt.chat.now.format"), lang == "zh-Hans" ? "zh-CN" : lang);
        return [Text.One("prompt.chat.now", ("时间", when)), .. Settings.Today.Lines(now, Settings.Pomodoro.DoneToday(now))];
    }

    /// 试一试 / 预览用哪只：桌面上看得见的第一只
    PetActor? VoiceActor() => Stage.Actors.FirstOrDefault(a => !a.IsHidden) ?? Stage.Actors.FirstOrDefault();

    /// 「看看会发什么」：这次「试一试」会发出去的全部文字
    public string VoicePreviewText()
    {
        if (VoiceActor() is not { } a) return Text.One("app.voice.preview.no_pet");
        var v = Settings.Voice;
        var to = v.Engine == VoiceEngineKind.Claude ? Text.One("app.voice.preview.to.claude", ("型号", v.Model.Title()))
                                                    : Text.One("app.voice.preview.to.apple");
        var turns = VoicePrompt.Chat([], VoiceTryMessage, VoiceToday(DateTimeOffset.Now));
        var chat = string.Join("\n", turns.Select(t => t.Who == ChatWho.You
            ? Text.One("app.voice.preview.line.you", ("话", t.Text))
            : Text.One("app.voice.preview.line.pet", ("名字", a.Name), ("话", t.Text))));
        return Text.One("app.voice.preview.text", ("发给", to), ("人设", VoiceSystem(a)), ("聊天", chat));
    }

    /// 设置页「会说话」一块
    VoiceInfo VoiceInfoNow()
    {
        var now = DateTimeOffset.Now;
        var v = Settings.Voice;
        var ledger = Settings.VoiceSpend;
        var (ok, why) = LocalVoice();
        return new VoiceInfo
        {
            On = v.On, Engine = v.Engine, Model = v.Model, DailyCap = v.DailyCap, ShareDetails = v.ShareDetails,
            LocalOK = ok, LocalWhy = why,
            KeyMasked = VoiceKeys.Masked(), KeyNote = voiceKeyNote,
            SpentToday = VoiceLedger.Money(ledger.Today(now)),
            SpentMonth = VoiceLedger.Money(ledger.ThisMonth(now)),
            RequestsToday = ledger.RequestsToday(now),
            OverCap = ledger.OverCap(v.DailyCap, now),
            Trying = voiceTrying, TryResult = voiceTry,
            Preview = voicePreviewShown ? VoicePreviewText() : null,
            Fake = PetStore.IsTestCopy,
            ChatCount = Store.ChatCount(),
            Books = BookInfos(),
        };
    }

    /// 设置页「会说话」里的操作；处理了返回 true
    bool PerformVoiceSetting(SettingsAction a)
    {
        switch (a)
        {
            case SettingsAction.SetVoiceOn on:
                Settings.Voice.On = on.On;
                // Windows 上本机模型基本用不了：第一次打开时直接换成 Claude（还没填 Key 会提示去填）
                if (on.On && Settings.Voice.Engine == VoiceEngineKind.Apple && !LocalVoice().Ok && !PetStore.IsTestCopy)
                    Settings.Voice.Engine = VoiceEngineKind.Claude;
                if (!on.On) { voiceTask?.Cancel(); voiceTrying = false; }
                ApplyBooks();
                ScheduleBooks();
                break;
            case SettingsAction.SetVoiceEngine e:
                Settings.Voice.Engine = e.Engine;
                voiceTry = null;
                RetryBooksSoon();
                break;
            case SettingsAction.SetVoiceModel md:
                Settings.Voice.Model = md.Model;
                voiceTry = null;
                RetryBooksSoon();
                break;
            case SettingsAction.SetVoiceCap c:
                Settings.Voice.DailyCap = c.Cap;
                RetryBooksSoon();
                break;
            case SettingsAction.SetVoiceShare sh:
                Settings.Voice.ShareDetails = sh.On;
                ApplyBooks();
                ScheduleBooks();
                break;
            case SettingsAction.SaveVoiceKey k:
                SaveVoiceKey(k.Key);
                RefreshSettings(force: true);
                return true;
            case SettingsAction.DeleteVoiceKey:
                VoiceKeys.Delete();
                voiceKeyNote = null;
                voiceTry = null;
                RefreshSettings(force: true);
                return true;
            case SettingsAction.TryVoice:
                TryVoice();
                RefreshSettings(force: true);
                return true;
            case SettingsAction.ToggleVoicePreview:
                voicePreviewShown = !voicePreviewShown;
                RefreshSettings(force: true);
                return true;
            case SettingsAction.RewriteBooks:
                RewriteBooks();
                RefreshSettings(force: true);
                return true;
            case SettingsAction.ClearChats:
            {
                // 正在回的都停下、嘴里的话收住（Mac 审计加的），再删；有删不掉的告诉你
                CancelChats();
                LastChatTurns = null;
                foreach (var x in Stage.Actors) x.Hush();
                int failures = Store.DeleteAllChats();
                LastClearChatFailures = failures;
                if (failures > 0) Alert(Text.One("talk.history.confirm.clear"), Text.One("app.chat.clear_failed", ("个数", $"{failures}")));
                RefreshSettings(force: true);
                return true;
            }
            case SettingsAction.OpenClaudeConsole:
                OpenUrl("https://console.anthropic.com/settings/keys");
                return true;
            default:
                return false;
        }
        SaveSettings();
        RefreshSettings(force: true);
        if (ChatWin != null) ChatNote();
        return true;
    }

    /// 改了 Key、模型、上限：之前没写成的台词本不用等 30 分钟，马上再试
    void RetryBooksSoon()
    {
        bookFailed.Clear();
        ScheduleBooks();
    }

    /// 浏览器打开网页（测试副本只记下来）
    void OpenUrl(string url)
    {
        LastOpenedUrl = url;
        if (PetStore.IsTestCopy) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception) { }
    }

    /// 存 Key：整理一下（去空白换行），不像 Key 的不收
    void SaveVoiceKey(string raw)
    {
        if (KeyMask.Clean(raw) is not { } k) { voiceKeyNote = Text.One("app.voice.key.not_a_key"); return; }
        if (!VoiceKeys.Save(k)) { voiceKeyNote = Text.One("app.voice.key.save_failed"); return; }
        voiceKeyNote = k.StartsWith("sk-ant-", StringComparison.Ordinal) ? null : Text.One("app.voice.key.saved_odd");
        voiceTry = null;
        RetryBooksSoon();
        if (ChatWin != null) ChatNote();
    }

    /// 试一试：桌面上的一只用现在选的模型回一句，告诉你通了没有、多久、花了多少
    public void TryVoice()
    {
        voiceTask?.Cancel();
        voiceTry = null;
        if (VoiceActor() is not { } a)
        {
            voiceTrying = false;
            voiceTry = new VoiceTry(false, Text.One("app.voice.try.no_pet"));
            return;
        }
        var system = VoiceSystem(a);
        var turns = VoicePrompt.Chat([], VoiceTryMessage, VoiceToday(DateTimeOffset.Now));
        var (req, err) = ReserveVoice(Bytes(system, turns));
        if (req == null)
        {
            voiceTrying = false;
            voiceTry = new VoiceTry(false, err!.Why, VoiceHint(err));
            return;
        }
        var (engine, paid) = (req.Engine, req.Paid);
        voiceTrying = true;
        var engineName = PetStore.IsTestCopy ? Text.One("app.voice.engine.fake")
            : Settings.Voice.Engine == VoiceEngineKind.Claude ? paid?.Title() ?? "Claude" : Text.One("app.voice.engine.apple");
        var start = DateTime.UtcNow;
        if (!Stage.IsConcealed) a.Say("…", 40, flavored: false);
        var cts = new CancellationTokenSource();
        voiceTask = cts;
        _ = Run();

        async Task Run()
        {
            var used = new VoiceUsage();
            try
            {
                var r = await engine.Complete(system, turns, cts.Token);
                used = r.Usage;
                if (cts.IsCancellationRequested) return;
                var text = VoicePrompt.Tidy(r.Text);
                var secs = Text.One("app.voice.try.seconds", ("秒数", (DateTime.UtcNow - start).TotalSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)));
                var detail = $"{engineName} · {secs}";
                if (paid is { } m)
                {
                    var cost = m.Price().Cost(r.Usage);
                    int inTokens = r.Usage.Input + r.Usage.CacheRead + r.Usage.CacheWrite;
                    detail += Text.One("app.voice.try.tokens", ("输入", $"{inTokens}"), ("输出", $"{r.Usage.Output}"), ("费用", VoiceCost(cost)));
                    if (PetStore.IsTestCopy) detail += Text.One("app.voice.try.test_copy");
                }
                else detail += Text.One("app.voice.try.free");
                // 试说结果是用户请求的回复。允许照常入睡，但不让晚安气泡覆盖它。
                if (!Stage.IsConcealed) a.SayImportant(text, 6);
                voiceTry = new VoiceTry(true, Text.One("app.voice.try.reply", ("名字", a.Name), ("话", text)), detail);
            }
            catch (Exception ex)
            {
                if (cts.IsCancellationRequested) return;
                a.Hush();
                var e = ex as VoiceError ?? VoiceError.Server(0, ex.Message);
                voiceTry = new VoiceTry(false, e.Why, VoiceHint(e));
            }
            finally { SettleVoice(req, used); }   // 取消了也记（已经花掉的）
            if (voiceTask == cts) voiceTrying = false;
            RefreshSettings(force: true);
        }
    }

    /// 出错了下一步怎么办
    public static string VoiceHint(VoiceError e) => e.Kind switch
    {
        VoiceErrorKind.NoKey => Text.One("app.voice.hint.no_key"),
        VoiceErrorKind.BadKey => Text.One("app.voice.hint.bad_key"),
        VoiceErrorKind.NoCredit => Text.One("app.voice.hint.no_credit"),
        VoiceErrorKind.Offline => Text.One("app.voice.hint.offline"),
        VoiceErrorKind.RateLimited or VoiceErrorKind.Overloaded or VoiceErrorKind.Timeout => Text.One("app.voice.hint.later"),
        VoiceErrorKind.Refused => Text.One("app.voice.hint.refused"),
        _ => "",
    };

    /// 「约 $0.014」
    public static string VoiceCost(double usd) => usd <= 0 ? "$0"
        : Text.One("app.voice.cost.about", ("金额", usd.ToString(usd >= 0.001 ? "0.000" : "0.0000", System.Globalization.CultureInfo.InvariantCulture)));

    /// 一次要发出去的请求（Mac 审计加的「先预留、再结算」）
    sealed class VoiceRequest(IVoiceEngine engine, ClaudeModel? paid)
    {
        public readonly Guid Id = Guid.NewGuid();
        public IVoiceEngine Engine => engine;
        public ClaudeModel? Paid => paid;
    }

    /// 已经发出去、还没结算的请求各预留了多少钱（按最多可能花的算）
    readonly Dictionary<Guid, double> voiceReservations = [];

    /// 发之前先预留：输入按字节数（比 token 多，宁多勿少）、输出按上限估；
    /// 加上今天已经花的、别的还在路上的，可能超过每天上限就不发
    (VoiceRequest? Request, VoiceError? Error) ReserveVoice(int bytes, bool book = false)
    {
        var (engine, paid, err) = PickVoice();
        if (engine == null) return (null, err);
        var r = new VoiceRequest(engine, paid);
        if (paid is not { } model) return (r, null);
        double estimate = model.Price().Cost(new VoiceUsage(Output: book ? ClaudeVoiceEngine.BookMaxTokens : ClaudeVoiceEngine.MaxTokens, CacheWrite: bytes + 1024));
        if (Settings.Voice.DailyCap is { } cap && Settings.VoiceSpend.Today(DateTimeOffset.Now) + voiceReservations.Values.Sum() + estimate > cap)
            return (null, VoiceError.Unavailable(Text.One("app.voice.estimate_limit", ("金额", VoiceLedger.Money(cap)))));
        voiceReservations[r.Id] = estimate;
        return (r, null);
    }

    /// 结算：按服务器报的用量记账，取消、出错也要记（已经花掉的钱）。每个请求只结一次
    void SettleVoice(VoiceRequest r, VoiceUsage usage)
    {
        if (!voiceReservations.Remove(r.Id)) return;
        Charge(r.Paid, usage);
    }

    static int Bytes(string system, IEnumerable<VoiceTurn> turns) =>
        System.Text.Encoding.UTF8.GetByteCount(system) + turns.Sum(t => System.Text.Encoding.UTF8.GetByteCount(t.Text));

    /// Claude 的话记账（本机模型免费）
    void Charge(ClaudeModel? model, VoiceUsage usage)
    {
        if (model is not { } m || usage == new VoiceUsage()) return;
        Settings.VoiceSpend.Add(m.Price().Cost(usage), DateTimeOffset.Now);
        SaveSettings();
        RefreshSettings();
    }
}
