using System.Text.Json.Nodes;
using static Tufty.Core.Tests.SourceStrings;

namespace Tufty.Core.Tests;

/// 共用文字（Text/text.json）和 Mac 版对得上：Mac 改了、加了、删了一句话，这里就会报错，提醒 Windows 跟着改。
/// 读的是仓库里 Mac 版的源代码（Sources/PetCore），所以在 GitHub 上自动检查时也会比
public class MacTextTests
{
    /// 已经翻到 Windows 的那部分 Mac 代码
    static readonly string[] MacFiles =
    [
        "Personality.swift", "PetBrain.swift", "Computer.swift", "Chat.swift", "Voice.swift", "Persona.swift",
        "LineBook.swift", "Preferences.swift", "Pomodoro.swift", "Outfit.swift", "Bodies.swift", "PetPack.swift",
        "PetStore.swift", "Model.swift", "Stats.swift", "Events.swift", "Profiles.swift",
    ];

    /// 有意和 Mac 不一样的地方：Windows 的说法 ← Mac 的说法（都是 Windows 上叫法不同的东西）
    internal static readonly Dictionary<string, string> WindowsWording = new()
    {
        ["嗝~ 吃掉了 {个数} 个文件\n(回收站里还能找回)"] = "嗝~ 吃掉了 {} 个文件\n(废纸篓里还能找回)",
        ["专注 25 分钟时它坐到屏幕下角安静看书，休息时间到了叫你起来动动。在托盘菜单或右键菜单里开始"] =
            "专注 25 分钟时它坐到屏幕下角安静看书，休息时间到了叫你起来动动。在菜单栏面板或右键菜单里开始",
        ["下载好了，它跑到屏幕边把文件叼回来放在身边，点一下在文件夹里显示"] = "下载好了，它跑到屏幕边把文件叼回来放在身边，点一下在访达里显示",
        ["本机模型"] = "Apple 本机模型",
    };

    /// Mac 版有、Windows 这边不用的话（只在 Mac 上才有的东西），和为什么
    static readonly Dictionary<string, string> MacOnly = new()
    {
        ["/tmp/旅行照片.zip"] = "演示用的下载文件路径：Windows 放在临时文件夹里",
        ["我的桌宠"] = "从很早的 Mac 版（只有一只桌宠的那种存档）搬数据时起的名字",
        ["Tufty: 从 DeskPet 文件夹搬数据没成功（继续用旧文件夹，旧数据一点没动）: {}"] = "Mac 版改名前的旧文件夹，Windows 没有",
    };

    static readonly string Root = RepoRoot();

    static List<Found> Mac() => MacFiles.SelectMany(f => Swift(Path.Combine(Root, "Sources", "PetCore", f))).ToList();

    static List<Found> Windows() =>
        Directory.GetFiles(Path.Combine(Root, "windows", "src", "Tufty.Core"), "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .SelectMany(CSharp).ToList();

    static JsonObject TextJson() =>
        (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Root, "windows", "src", "Tufty.Core", "Text", "text.json")))!;

    static IEnumerable<(string Key, string[] Lines)> Entries() =>
        TextJson().Where(kv => kv.Key is not ("说明" or "version"))
            .Select(kv => (kv.Key, kv.Value is JsonArray a ? a.Select(x => x!.GetValue<string>()).ToArray() : [kv.Value!.GetValue<string>()]));

    static string MacForm(string windowsLine) => WindowsWording.TryGetValue(windowsLine, out var m) ? m : windowsLine;

    /// text.json 里的每一句 Mac 版都有（有意不同的按 Mac 的说法找）
    [Fact]
    public void EveryLineIsFromMac()
    {
        var mac = Mac().Select(f => Normalize(f.Text)).ToHashSet();
        var missing = Entries().SelectMany(e => e.Lines.Select(l => $"{e.Key}: {l}"))
            .Where(s => !mac.Contains(Normalize(MacForm(s[(s.IndexOf(": ") + 2)..])))).ToList();
        Assert.True(missing.Count == 0, "Mac 版里找不到这些（Mac 改了？）：\n" + string.Join("\n", missing));
    }

    /// 一组台词的顺序和 Mac 一样（同一个随机种子才会挑到同一句）
    [Fact]
    public void LineOrderMatchesMac()
    {
        var mac = Mac();
        var bad = new List<string>();
        foreach (var (key, lines) in Entries().Where(e => e.Lines.Length > 1))
        {
            bool ok = mac.GroupBy(f => f.File).Any(file =>
            {
                var seq = file.Select(f => Normalize(f.Text)).ToList();
                int at = -1;
                foreach (var l in lines)
                {
                    at = seq.IndexOf(Normalize(MacForm(l)), at + 1);
                    if (at < 0) return false;
                }
                return true;
            });
            if (!ok) bad.Add(key);
        }
        Assert.True(bad.Count == 0, "顺序和 Mac 不一样：\n" + string.Join("\n", bad));
    }

    /// Mac 版的每一句中文 Windows 都有（在 text.json 里，或者还写在代码里的提示词这些）
    [Fact]
    public void EveryMacLineIsOnWindows()
    {
        var win = Windows().Select(f => Normalize(f.Text))
            .Concat(Entries().SelectMany(e => e.Lines).Select(Normalize))
            .Concat(WindowsWording.Values.Select(Normalize)).ToHashSet();
        var missing = Mac().Where(f => HasChinese(f.Text) && !win.Contains(Normalize(f.Text)) && !MacOnly.ContainsKey(f.Text))
            .Select(f => $"{f.File}: {f.Text.Replace("\n", "\\n")}").Distinct().ToList();
        Assert.True(missing.Count == 0, "Windows 还没有这些（Mac 新加的？）：\n" + string.Join("\n", missing));
    }

    /// 有意不同的那几处：Windows 的说法确实在用，Mac 的说法 Mac 版还在（Mac 改了就要回来看看）
    [Fact]
    public void WindowsWordingStillApplies()
    {
        var lines = Entries().SelectMany(e => e.Lines).Concat(Windows().Select(f => f.Text)).ToHashSet();
        var mac = Mac().Select(f => f.Text).ToHashSet();
        foreach (var (win, macForm) in WindowsWording)
        {
            Assert.True(lines.Contains(win), $"没在用：{win}");
            Assert.True(mac.Contains(macForm), $"Mac 版已经没有这句了：{macForm}");
        }
        foreach (var m in MacOnly.Keys) Assert.True(mac.Contains(m), $"Mac 版已经没有这句了：{m}");
    }
}
