using System.Text.RegularExpressions;
using static Tufty.Core.Tests.SourceStrings;

namespace Tufty.Core.Tests;

/// 共用文字表（text/zh-Hans/*.json，Mac 和 Windows 共用）在 Windows 这边：代码要的键都有、win. 开头的都有人用、用到的句子占位符没写错。
/// 文字表里还有很多 Windows 还没做到的界面文字（Mac 在用），所以不查「没人用」，只查 win. 开头的
public class TextTests
{
    static readonly string Src = Path.Combine(RepoRoot(), "windows", "src");   // 所有 Windows 代码（界面、App 里也有只在 Windows 用的字）

    static IEnumerable<string> SourceFiles() =>
        Directory.GetFiles(Src, "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"));

    /// 把按枚举拼键的地方（性格、联动项、设置项……）每个值都问一遍
    static void AskEverything()
    {
        foreach (var p in Enum.GetValues<PetPersonality>())
        {
            _ = p.Title(); _ = p.Blurb(); _ = p.Sample(); _ = p.IdleLines(); _ = p.PetLines(); _ = p.PokeLines(); _ = p.EatLines();
            _ = p.GreetLines("x"); _ = p.ReplyLines(); _ = p.RaceLines(); _ = p.LostFoodLines("x"); _ = p.WinLines("x");
            _ = p.SnuggleLines(); _ = p.ChatLines();
        }
        foreach (var l in Enum.GetValues<PetLink>()) { _ = l.Name(); _ = l.Detail(); _ = l.Permission(); }
        foreach (var r in Enum.GetValues<QuietReason>()) _ = r.Title();
        foreach (var f in Enum.GetValues<ReminderFrequency>()) { _ = f.Title(); _ = f.Detail(); }
        foreach (var ph in Enum.GetValues<Pomodoro.Phase>()) _ = Pomodoro.Title(ph);
        foreach (var s in Enum.GetValues<TagalongSize>()) _ = s.Title();
        foreach (var h in Enum.GetValues<HatKind>()) _ = h.Name();
        foreach (var g in Enum.GetValues<GlassesKind>()) _ = g.Name();
        foreach (var n in Enum.GetValues<NeckKind>()) _ = n.Name();
        foreach (var e in Enum.GetValues<PetPack.ReadError>()) _ = PetPack.MessageFor(e);
        foreach (var m in Enum.GetValues<ClaudeModel>()) _ = m.Blurb();
        foreach (var (id, _) in BodyCatalog.All) _ = BodyCatalog.Blurb(id);
        var d = new DayTally();
        foreach (var k in Enum.GetValues<DayTally.Kind>()) d.Bump(k, B.T0, zone: B.Utc);
        Assert.Equal(Enum.GetValues<DayTally.Kind>().Length + 1, d.Lines(B.T0, pomodoros: 1, B.Utc).Count);
        foreach (var l in Enum.GetValues<PetLink>()) foreach (var h in Happening.Demo(l)) _ = h.TagalongLine;
        _ = new Happening.BatteryLow(10).TagalongLine; _ = new Happening.PluggedIn().TagalongLine; _ = new Happening.Overheated().TagalongLine;
        _ = new Happening.BreakStarted().TagalongLine; _ = new Happening.MeetingEnded().TagalongLine; _ = new Happening.TypedLong().TagalongLine;
    }

    /// 代码里写的键文字表里都有；只有 Windows 用的（win. 开头）都有地方用
    [Fact]
    public void KeysMatchCode()
    {
        AskEverything();
        var literals = SourceFiles().SelectMany(CSharp).Select(f => f.Text).ToHashSet();
        var keys = Text.Keys.ToHashSet();
        // 代码里直接写的键：Text.One("…") / Text.Lines("…")，还有 a ? "pet.x" : "pet.y" 这样的
        var written = SourceFiles().SelectMany(p => Regex.Matches(File.ReadAllText(p), "\"([a-z][A-Za-z]*(?:\\.[A-Za-z]+)+)\"").Select(m => m.Groups[1].Value))
            .Where(k => !k.EndsWith(".png") && !k.EndsWith(".json") && !k.EndsWith(".onnx"))   // 文件名不是键
            .Where(k => k.Split('.')[0] is "pet" or "link" or "tagalong" or "chat" or "today" or "personality" or "body" or "pack"
                        or "outfit" or "voice" or "quiet" or "frequency" or "pomodoro" or "model").ToHashSet();
        var wrong = written.Where(k => !keys.Contains(k)).ToList();
        Assert.True(wrong.Count == 0, "代码里写了、文字表里没有：" + string.Join("、", wrong));
        var unused = keys.Where(k => k.StartsWith("win.") && !literals.Contains(k) && !Text.Asked.ContainsKey(k)).ToList();
        Assert.True(unused.Count == 0, "只有 Windows 用、却没用到的：" + string.Join("、", unused));
    }

    /// Windows 用到的句子，占位符只用这几个；一句话和一组不混用
    [Fact]
    public void PlaceholdersAreKnown()
    {
        AskEverything();
        string[] known = ["名字", "个数", "日历", "网站", "百分比", "App", "文件名", "时间", "会议",
                          // 提示词、试听那句里的（填人设、字数，不是给台词本的）
                          "字数", "性格", "说明", "关系", "风格", "口头禅", "称呼", "小事", "键", "占位符", "台词",
                          // 设置页（W5.5）
                          "语言", "快捷键", "原来的快捷键", "大小", "版本", "路径",
                          // 会说话（W7.3）
                          "代码", "原因", "金额", "型号", "话", "发给", "人设", "聊天", "输入", "输出", "费用", "秒数",
                          "今天花的", "次数", "这个月花的", "美元", "人民币", "价钱", "模型", "上限", "作者",
                          // 出问题时（W7.4）
                          "符号", "位置", "详情", "联动", "开关", "桌面上个数", "提醒", "躲边", "窗口上玩", "全屏安静", "跟班", "会说话",
                          "是否", "系统", "机型", "屏幕", "异常", "构建号"];
        foreach (var k in Text.Asked.Keys.Where(Text.Keys.Contains).ToList())
            foreach (var line in Text.Lines(k))
            {
                Assert.False(string.IsNullOrWhiteSpace(line), k);
                foreach (Match m in Regex.Matches(line, "\\{([^}]*)\\}")) Assert.Contains(m.Groups[1].Value, known);
                Assert.Equal(line.Count(c => c == '{'), line.Count(c => c == '}'));
            }
        Assert.Throws<InvalidOperationException>(() => Text.One("pet.hungry"));
        Assert.Throws<KeyNotFoundException>(() => Text.Lines("没有这个"));
        Assert.Equal(["嗨，阿呆!", "你好呀~", "又见面啦"], Text.Lines("personality.easygoing.greet", ("名字", "阿呆")));
        Assert.Equal("shortBreak", Text.KeyOf(Pomodoro.Phase.ShortBreak));
    }

    /// 填好的句子和原来写在代码里的一样（抽查几处带数字、带名字的）
    [Fact]
    public void FilledLinesReadRight()
    {
        Assert.Equal("电量只剩 15% 了", new Happening.BatteryLow(15).TagalongLine);
        Assert.Equal("10:30 要开会：周会", new Happening.MeetingSoon("周会", "10:30").TagalongLine);
        Assert.Equal("嗝~ 吃掉了 3 个文件\n(回收站里还能找回)", Text.One("pet.ateFiles", ("个数", "3")));
        Assert.Equal("桌宠 2", PetStore.NextDefaultName(["桌宠 1"]));
        Assert.Equal("猫猫", BodyCatalog.Name(PetStyle.Cat));
        Assert.Equal("软乎乎的团子身\n没有手脚，一蹦一蹦", BodyCatalog.Blurb(PetStyle.Mochi));
        Assert.Equal("毛线帽、墨镜", new Outfit(HatKind.Beanie, GlassesKind.Shades).Summary);
        var b = B.Standing();
        b.Perform(new Happening.BatteryLow(12), new Cue());
        Assert.Contains(B.Lines(b.Drain()).Single(), new[] { "快没电了…(12%)", "好困… 电量只有 12%", "给电脑充充电吧" });
    }
}
