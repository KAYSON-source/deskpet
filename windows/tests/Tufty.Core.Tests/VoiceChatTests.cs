using System.Text.Json.Nodes;
using static Tufty.Core.Tests.B;

namespace Tufty.Core.Tests;

/// 照着 Mac 版 ChatTests、LineBookTests、PersonaTests、VoiceTests 里的规则部分翻的（存档部分在 ModelTests）
public class VoiceChatTests
{
    // MARK: - 聊天

    /// 聊天记录：空的不记、最多留 200 句、带给模型的只要这一次的最近 20 句
    [Fact]
    public void ChatLogKeepsAndTrims()
    {
        var log = new ChatLog();
        log.Add(ChatWho.You, "   ", T0);
        Assert.True(log.IsEmpty);
        for (int i = 0; i < 250; i++) log.Add(i % 2 == 0 ? ChatWho.You : ChatWho.Pet, $" 第{i}句 ", T0.AddSeconds(i));
        Assert.True(log.Count == ChatLog.Keep && log.Lines[0].Text == "第50句");
        var r = log.Recent(T0.AddSeconds(300));
        Assert.Equal(VoicePrompt.HistoryLimit, r.Count);
        Assert.Equal(new VoiceTurn(ChatWho.Pet, "第249句"), r[^1]);
    }

    /// 隔了很久再聊：之前的不带（中间断开的地方往前都不要）
    [Fact]
    public void ChatLogFreshAfterGap()
    {
        var log = new ChatLog();
        log.Add(ChatWho.You, "昨天的话", T0);
        log.Add(ChatWho.Pet, "昨天的回答", T0.AddSeconds(5));
        var later = T0 + ChatLog.FreshAfter + TimeSpan.FromSeconds(100);
        Assert.Empty(log.Recent(later));
        log.Add(ChatWho.You, "今天", later);
        Assert.Equal([new VoiceTurn(ChatWho.You, "今天")], log.Recent(later.AddSeconds(1)));
        Assert.Equal(log, ChatLog.From(JsonNode.Parse(log.ToJsonString())!));
    }

    /// 今天的小事：只记次数、跨天清零、没发生的不说、番茄钟加在后面
    [Fact]
    public void DayTallyCountsAndLines()
    {
        var d = new DayTally();
        d.Bump(DayTally.Kind.Fed, T0, by: 2, Utc);
        d.Bump(DayTally.Kind.Fed, T0, zone: Utc);
        d.Bump(DayTally.Kind.Screenshot, T0, zone: Utc);
        d.Bump(DayTally.Kind.Petted, T0, by: 0, Utc);
        Assert.Equal(3, d.Count(DayTally.Kind.Fed, T0, Utc));
        Assert.Equal(["用户今天喂了你 3 个文件", "今天截了 1 次图", "今天完成了 2 个番茄钟"], d.Lines(T0, pomodoros: 2, Utc));
        var tomorrow = T0.AddDays(1);
        Assert.True(d.Count(DayTally.Kind.Fed, tomorrow, Utc) == 0 && d.Lines(tomorrow, zone: Utc).Count == 0);
        d.Bump(DayTally.Kind.Meeting, tomorrow, zone: Utc);
        Assert.Equal(["今天开了 1 次视频会议"], d.Lines(tomorrow, zone: Utc));
        var s = new AppSettings { Today = d };
        Assert.Equal(d, AppSettings.From(JsonNode.Parse(s.ToJsonString())!).Today);
    }

    /// 没模型时：按话里的意思挑几句，其他按性格
    [Fact]
    public void ChatFallbackReplies()
    {
        var rng = new PetRandom(7);
        string[] night = ["晚安~ 早点睡", "晚安，做个好梦", "嗯嗯 晚安"], morning = ["早呀~", "早！今天也加油", "早上好~"];
        Assert.Contains(ChatFallback.Reply("我睡了晚安", PetPersonality.Lively, rng), night);
        Assert.Contains(ChatFallback.Reply("今天好累", PetPersonality.Lazy, rng), new[] { "辛苦啦，歇会儿吧", "抱抱你", "我陪着你呢" });
        Assert.Contains(ChatFallback.Reply("我去早点睡了", PetPersonality.Lively, rng), night);   // 不是「早呀」
        Assert.Contains(ChatFallback.Reply("困了，睡觉去", PetPersonality.Lively, rng), night);
        Assert.Contains(ChatFallback.Reply("早", PetPersonality.Lively, rng), morning);
        Assert.Contains(ChatFallback.Reply("早上好呀", PetPersonality.Lively, rng), morning);
        foreach (var p in Enum.GetValues<PetPersonality>())
            Assert.Contains(ChatFallback.Reply("我今天去公园了", p, rng), ChatFallback.Lines(p));
    }

    // MARK: - 台词本

    static LineBook Book(Dictionary<string, List<string>> lines) => new(lines, T0, "fp", "测试");

    /// 读模型写的：前后有废话也能找到 JSON；不合格的句子丢掉；太少就不算写成
    [Fact]
    public void LineBookParseAndClean()
    {
        var obj = new JsonObject();
        foreach (var k in Enum.GetValues<LineKey>())
        {
            string raw = Json.Raw.Of(k);
            obj[raw] = new JsonArray($"{raw} 第一句", $"「{raw} 第二句」");
        }
        obj["batteryLow"] = new JsonArray("只剩 {电量} 啦", "{密码} 是多少", new string('长', 40), "两行\n不行", "**加粗**");
        obj["downloaded"] = new JsonArray("{文件名} 到啦", "快递到了");
        obj["meetingSoon"] = new JsonArray("{时间} 开「{会议}」", "{时间} 有会哦");
        obj["screenshot"] = new JsonArray("咔嚓", "咔嚓", "茄子");
        string json = obj.ToJsonString();
        var parsed = LineBook.Parse("好的，这是台词本：\n" + json + "\n希望你喜欢", details: false)!;
        Assert.Equal(["只剩 {电量} 啦"], parsed["batteryLow"]);           // 别的占位符、太长、两行、Markdown 都丢掉
        Assert.Equal(["快递到了"], parsed["downloaded"]);                 // 没开「带具体内容」：{文件名} 的不收
        Assert.Equal(["{时间} 有会哦"], parsed["meetingSoon"]);
        Assert.Equal(["咔嚓", "茄子"], parsed["screenshot"]);             // 重复的去掉
        Assert.Equal(["busy 第一句", "busy 第二句"], parsed["busy"]);     // 去引号
        var withDetails = LineBook.Parse(json, details: true)!;
        Assert.Equal(["{文件名} 到啦", "快递到了"], withDetails["downloaded"]);
        Assert.Equal(2, withDetails["meetingSoon"].Count);
        // 占位符放错了事：截图不能用 {时间}
        Assert.Null(LineBook.Clean("{时间} 咔嚓", LineKey.Screenshot, details: true));
        // 太少、不是 JSON
        Assert.Null(LineBook.Parse("""{"busy":["好热"],"cooled":["凉快"]}""", details: false));
        Assert.Null(LineBook.Parse("我不想写", details: false));
    }

    /// 挑一句：填好占位符；值没有、不让带具体内容的跳过；几只错开；尽量不和上次重样；没有就 null
    [Fact]
    public void LineBookPick()
    {
        var b = Book(new()
        {
            ["meetingSoon"] = ["{时间} 开「{会议}」啦", "{时间} 有会哦"],
            ["screenshot"] = ["咔嚓", "茄子", "拍好看点"],
            ["downloaded"] = ["{文件名} 到啦"],
        });
        var v = new Dictionary<LinePlaceholder, string> { [LinePlaceholder.Time] = "10:30", [LinePlaceholder.Meeting] = "周会" };
        var none = new Dictionary<LinePlaceholder, string>();
        var file = new Dictionary<LinePlaceholder, string> { [LinePlaceholder.File] = "a.pdf" };
        Assert.Equal("10:30 有会哦", b.Pick(LineKey.MeetingSoon, new Cue(), v, details: false));
        Assert.Equal("10:30 开「周会」啦", b.Pick(LineKey.MeetingSoon, new Cue(), v, details: true));
        Assert.Null(b.Pick(LineKey.Downloaded, new Cue(), file, details: false));
        Assert.Equal("a.pdf 到啦", b.Pick(LineKey.Downloaded, new Cue(), file, details: true));
        Assert.Null(b.Pick(LineKey.Downloaded, new Cue(), none, details: true));             // 没给值
        Assert.Null(b.Pick(LineKey.Busy, new Cue(), none, details: true));                   // 没写这种事
        string? a0 = b.Pick(LineKey.Screenshot, new Cue(0, 4), none, details: false);
        string? a1 = b.Pick(LineKey.Screenshot, new Cue(1, 4), none, details: false);
        Assert.NotEqual(a0, a1);
        Assert.NotEqual(a0, b.Pick(LineKey.Screenshot, new Cue(0, 4), none, details: false, avoid: a0));
    }

    /// 什么时候重写、什么时候不用了；指纹跟着人设变
    [Fact]
    public void LineBookFreshness()
    {
        var b = Book(new() { ["busy"] = ["热"] });
        Assert.False(b.NeedsRefresh(T0.AddHours(1), "fp"));
        Assert.True(b.NeedsRefresh(T0.AddHours(1), "别的"));
        Assert.True(b.NeedsRefresh(T0 + LineBook.RefreshAfter + TimeSpan.FromSeconds(1), "fp"));
        Assert.False(b.NeedsRefresh(T0.AddDays(2), "fp"));     // 3 天一本
        Assert.True(b.IsUsable(T0.AddDays(6)) && !b.IsUsable(T0.AddDays(8)));
        var p = new PetPersona { Nickname = "老板" };
        string f1 = LineBook.MakeFingerprint("阿呆", PetPersonality.Lively, p, false);
        Assert.Equal(f1, LineBook.MakeFingerprint("阿呆", PetPersonality.Lively, p, false));
        Assert.NotEqual(f1, LineBook.MakeFingerprint("阿呆", PetPersonality.Lazy, p, false));
        Assert.NotEqual(f1, LineBook.MakeFingerprint("阿呆", PetPersonality.Lively, new PetPersona { Nickname = "宝" }, false));
        Assert.NotEqual(f1, LineBook.MakeFingerprint("阿呆", PetPersonality.Lively, p, true));
        Assert.Equal(b, LineBook.From(JsonNode.Parse(b.ToJsonString())!));
    }

    /// 指纹的算法：FNV-1a 64 位、小写十六进制不补零（和 Mac 的 String(h, radix: 16) 一样）
    [Fact]
    public void FingerprintIsFnv1a()
    {
        // 空人设、名字为空、随和、不带具体内容：文字是 "\u001Feasygoing\u001F\u001F\u001F\u001F\u001F\u001F0"
        string text = "\u001Feasygoing\u001F\u001F\u001F\u001F\u001F\u001F0";
        ulong h = 0xcbf29ce484222325;
        foreach (byte c in System.Text.Encoding.UTF8.GetBytes(text)) h = unchecked((h ^ c) * 0x100000001b3);
        Assert.Equal(h.ToString("x"), LineBook.MakeFingerprint("", PetPersonality.Easygoing, new PetPersona(), false));
        // 已知答案：FNV-1a 64 位 "a" = af63dc4c8601ec8c
        ulong a = unchecked((0xcbf29ce484222325 ^ (ulong)'a') * 0x100000001b3);
        Assert.Equal("af63dc4c8601ec8c", a.ToString("x"));
    }

    /// 发给模型的请求：每种事都有，没有具体文件名、会议名；占位符按设置给；Schema 是合法 JSON
    [Fact]
    public void LineBookPromptText()
    {
        string off = LineBookPrompt.Request(details: false);
        foreach (var k in Enum.GetValues<LineKey>()) Assert.Contains($"- {Json.Raw.Of(k)}：", off);
        Assert.True(off.Contains("{时间}") && off.Contains("{电量}") && !off.Contains("{文件名}") && !off.Contains("{会议}"));
        string on = LineBookPrompt.Request(details: true);
        Assert.True(on.Contains("{文件名}") && on.Contains("{会议}") && on.Contains("{App}"));
        // 写台词本的 system：有人设，没有聊天的「一两句、不超过 40 个字」，要 JSON
        string sys = LineBookPrompt.System("阿呆", PetPersonality.Tsundere, new PetPersona { Nickname = "老板", Catchphrases = ["绝了"] });
        Assert.True(sys.Contains("「阿呆」") && sys.Contains("「绝了」") && sys.Contains("称呼用户为「老板」") && sys.Contains("JSON"));
        Assert.True(!sys.Contains("不超过 40 个字") && !sys.Contains("一两句"));
        Assert.Contains("。\n这次不是聊天", sys);              // 和 Mac 一样：接在人设后面换一行（不空行）
        Assert.DoesNotContain("\n\n\n", sys);
        var schema = (JsonObject)JsonNode.Parse(LineBookPrompt.Schema)!;
        Assert.Equal(Enum.GetValues<LineKey>().Length, schema["required"]!.AsArray().Count);
    }

    /// 大脑：有台词本时说台词本里的（原样说），没有的事、没开带具体内容的退回内置
    [Fact]
    public void BrainUsesLineBook()
    {
        var b = Make(1);
        b.AutoHide = false;
        b.Start();
        for (int k = 0; k < 30; k++)
        {
            b.Tick(new BrainInput(Frame));
            if (b.Mode == PetMode.Falling) b.Handle(new BodyEvent.Landed(0, true));
        }
        b.Drain();
        b.Perform(new Happening.Screenshot(), new Cue());
        Assert.Contains(b.Drain(), e => e is PetEffect.Say);                        // 没台词本：内置
        b.LineBook = Book(new() { ["screenshot"] = ["（台词本）咔嚓"], ["meetingSoon"] = ["{时间} 开「{会议}」啦"] });
        b.Perform(new Happening.Screenshot(), new Cue());
        Assert.Contains(new PetEffect.SayAsIs("（台词本）咔嚓", 2.8), b.Drain());
        b.Perform(new Happening.MeetingSoon("周会", "10:30"), new Cue());
        Assert.DoesNotContain(b.Drain(), e => e is PetEffect.SayAsIs);               // 没开带具体内容：内置
        b.BookDetails = true;
        b.Perform(new Happening.MeetingSoon("周会", "10:30"), new Cue());
        Assert.Contains(new PetEffect.SayAsIs("10:30 开「周会」啦", 4), b.Drain());
        b.Perform(new Happening.Screenshot(), new Cue(Quiet: true));
        Assert.DoesNotContain(b.Drain(), e => e is PetEffect.SayAsIs);               // 免打扰：不出声
    }

    // MARK: - 人设

    static readonly PetPersona Friend = new() { Nickname = "老板", Catchphrases = ["绝了", "冲冲冲"] };

    [Fact]
    public void PersonaLines()
    {
        Assert.Equal(["a", "b", "c"], PetPersona.Lines("a\n\nb\r\nc"));
    }

    /// 混进台词：多试几次，称呼、口头禅都会出现，但不是每句都有；句子本身还在
    [Fact]
    public void FlavorMixesNicknameAndCatchphrase()
    {
        var rng = new PetRandom(7);
        int withNick = 0, withPhrase = 0, plain = 0;
        for (int k = 0; k < 400; k++)
        {
            string s = PersonaFlavor.Apply("你的文件到啦", Friend, rng);
            if (s.StartsWith("老板的文件到啦")) withNick++; else Assert.StartsWith("你的文件到啦", s);
            if (s.EndsWith(" 绝了") || s.EndsWith(" 冲冲冲")) withPhrase++;
            if (s == "你的文件到啦") plain++;
        }
        // 称呼约 40%，口头禅约 20%
        Assert.InRange(withNick, 120, 200);
        Assert.InRange(withPhrase, 50, 120);
        Assert.True(plain > 100);
    }

    /// 只换第一个「你」，「你们」不换；已经有称呼的不再换
    [Fact]
    public void FlavorNicknameRules()
    {
        var nickOnly = new PetPersona { Nickname = "宝" };
        var rng = new PetRandom(1);
        var seen = new HashSet<string>();
        for (int k = 0; k < 100; k++) seen.Add(PersonaFlavor.Apply("你忙你的，不用管我", nickOnly, rng));
        Assert.Equal(new HashSet<string> { "你忙你的，不用管我", "宝忙你的，不用管我" }, seen);
        for (int k = 0; k < 50; k++) Assert.Equal("你们好呀", PersonaFlavor.Apply("你们好呀", nickOnly, rng));
        for (int k = 0; k < 50; k++) Assert.Equal("宝，你回来啦", PersonaFlavor.Apply("宝，你回来啦", nickOnly, rng));
    }

    /// 动作描写、打呼噜、一个字的、已经很长的不加口头禅
    [Fact]
    public void FlavorLeavesSomeLinesAlone()
    {
        var rng = new PetRandom(3);
        foreach (var line in new[] { "(发呆)", "（偷看你）", "…", "zzZ", "晚安… zzZ", "嗯" })
            for (int k = 0; k < 30; k++) Assert.Equal(line, PersonaFlavor.Apply(line, Friend, rng));
        string longLine = new('长', 28);
        for (int k = 0; k < 50; k++) Assert.DoesNotContain("冲冲冲", PersonaFlavor.Apply(longLine, Friend, rng));
        // 没有人设：一个字都不动
        for (int k = 0; k < 50; k++) Assert.Equal("你的文件到啦", PersonaFlavor.Apply("你的文件到啦", new PetPersona(), rng));
    }

    /// 试听的一句一定带上称呼和口头禅
    [Fact]
    public void PersonaSample()
    {
        Assert.Equal("老板，哼，才不是在等你呢 绝了", PersonaFlavor.Sample(Friend, PetPersonality.Tsundere));
        Assert.Equal(PetPersonality.Lively.Sample(), PersonaFlavor.Sample(new PetPersona(), PetPersonality.Lively));
    }

    // MARK: - 会说话

    /// 价格：按官方价算一次花多少
    [Fact]
    public void VoicePriceCost()
    {
        var u = new VoiceUsage(Input: 2000, Output: 300);
        Assert.InRange(ClaudeModel.Opus.Price().Cost(u), 0.014 - 1e-9, 0.014 + 1e-9);
        Assert.InRange(ClaudeModel.Haiku.Price().Cost(u), 0.00035 - 1e-9, 0.00035 + 1e-9);
        var cached = new VoiceUsage(100, 100, 1000, 500);
        double want = (400 + 2000 + 200 + 2500) / 1_000_000.0;
        Assert.InRange(ClaudeModel.Opus.Price().Cost(cached), want - 1e-12, want + 1e-12);
        Assert.True(!ClaudeModel.Haiku.HasServerFallback() && ClaudeModel.Opus.HasServerFallback());
    }

    /// 花费：按天、按月记，跨天清零；到上限了
    [Fact]
    public void VoiceLedgerDaysAndCap()
    {
        var d1 = T0; var d2 = d1.AddDays(1);
        var l = new VoiceLedger();
        l.Add(0.4, d1, Utc); l.Add(0.7, d1, Utc);
        Assert.True(Math.Abs(l.Today(d1, Utc) - 1.1) < 1e-9 && l.DayRequests == 2);
        Assert.True(l.OverCap(1, d1, Utc) && !l.OverCap(null, d1, Utc) && !l.OverCap(3, d1, Utc));
        Assert.True(l.Today(d2, Utc) == 0 && !l.OverCap(1, d2, Utc));   // 第二天清零
        l.Add(0.2, d2, Utc);
        Assert.True(Math.Abs(l.ThisMonth(d2, Utc) - 1.3) < 1e-9);
        Assert.Equal("$0", VoiceLedger.Money(0));
        Assert.Equal("不到 $0.01", VoiceLedger.Money(0.004));
        Assert.Equal("$0.13", VoiceLedger.Money(0.126));
    }

    /// 人设写进 system：名字、性格、关系、风格、口头禅、称呼、例句、说话规则
    [Fact]
    public void VoiceSystemPrompt()
    {
        var p = new PetPersona { Nickname = "老板", Catchphrases = ["绝了"], Style = "爱抬杠", Relationship = "大学室友", Examples = ["你又熬夜?"] };
        string s = VoicePrompt.System("阿呆", PetPersonality.Tsundere, p);
        foreach (var want in new[] { "「阿呆」", "傲娇", "大学室友", "爱抬杠", "「绝了」", "称呼用户为「老板」", "- 你又熬夜?", "不超过 40 个字", "不假装是朋友本人" })
            Assert.Contains(want, s);
        Assert.Contains("\n说话规则：", s);                   // 和 Mac 一样：换一行（不空行）
        Assert.DoesNotContain("\n\n\n", s);
        Assert.DoesNotContain("\r", s);
        string plain = VoicePrompt.System("团子", PetPersonality.Easygoing, new PetPersona());
        Assert.True(plain.Contains("称呼用户为「你」") && !plain.Contains("口头禅") && !plain.Contains("你们的关系"));
    }

    /// 聊天：只带最近 20 句；开头是它说的去掉；今天的小事放在你这句前面；连着两句你说的合成一句
    [Fact]
    public void VoiceChatTurns()
    {
        var history = new List<VoiceTurn> { new(ChatWho.Pet, "我来啦") };
        for (int i = 0; i < 30; i++) history.Add(new(i % 2 == 0 ? ChatWho.You : ChatWho.Pet, $"第{i}句"));
        var t = VoicePrompt.Chat(history, "在吗", ["完成了 3 个番茄", "喂了 2 个文件"]);
        Assert.True(t[0].Who == ChatWho.You && t[^1].Who == ChatWho.You);
        Assert.True(t.Count <= VoicePrompt.HistoryLimit + 1);
        Assert.Equal("（今天的小事：完成了 3 个番茄；喂了 2 个文件）\n在吗", t[^1].Text);
        Assert.True(t.Zip(t.Skip(1)).All(x => x.First.Who != x.Second.Who));     // 一问一答交替
        Assert.Equal([new VoiceTurn(ChatWho.You, "你好\n人呢")], VoicePrompt.Chat([new(ChatWho.You, "你好")], "人呢", []));
        // 中间连着两句你说的也合成一句；今天的小事放在最前面
        var mid = VoicePrompt.Chat([new(ChatWho.You, "累"), new(ChatWho.You, "在吗"), new(ChatWho.Pet, "在")], "吃了吗", ["截了 1 次图"]);
        Assert.Equal([new VoiceTurn(ChatWho.You, "累\n在吗"), new VoiceTurn(ChatWho.Pet, "在"), new VoiceTurn(ChatWho.You, "（今天的小事：截了 1 次图）\n吃了吗")], mid);
    }

    /// 回答整理：去引号、换行，太长截短
    [Fact]
    public void VoiceTidy()
    {
        Assert.Equal("好哒", VoicePrompt.Tidy("  「好哒」 "));
        Assert.Equal("第一行 第二行", VoicePrompt.Tidy("第一行\n第二行"));
        string longReply = VoicePrompt.Tidy(new string('长', 200));
        Assert.True(SwiftText.Count(longReply) == VoicePrompt.ReplyLimit * 2 + 1 && longReply.EndsWith('…'));
    }
}
