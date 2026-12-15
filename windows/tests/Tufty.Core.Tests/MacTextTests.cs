using System.Text.Json.Nodes;
using static Tufty.Core.Tests.SourceStrings;

namespace Tufty.Core.Tests;

/// 文字表（仓库根目录 text/zh-Hans/*.json）Mac 和 Windows 读的是同一份，所以不用再逐句对照 Mac 的源代码。
/// 这里只管有意和 Mac 不一样的那几处说法：文字表里不带后缀的是 Mac 的说法，「键@windows」是 Windows 的
public class MacTextTests
{
    /// 有意和 Mac 不一样的地方：Windows 的说法 ← Mac 的说法（共用测试题拿 Mac 的答案来比时先换成 Windows 的说法）
    internal static readonly Dictionary<string, string> WindowsWording = new()
    {
        ["嗝~ 吃掉了 {个数} 个文件\n(回收站里还能找回)"] = "嗝~ 吃掉了 {} 个文件\n(废纸篓里还能找回)",
        ["专注 25 分钟时它坐到屏幕下角安静看书，休息时间到了叫你起来动动。在托盘菜单或右键菜单里开始"] =
            "专注 25 分钟时它坐到屏幕下角安静看书，休息时间到了叫你起来动动。在菜单栏面板或右键菜单里开始",
        ["下载好了，它跑到屏幕边把文件叼回来放在身边，点一下在文件夹里显示"] = "下载好了，它跑到屏幕边把文件叼回来放在身边，点一下在访达里显示",
        ["本机模型"] = "Apple 本机模型",
        ["你是桌面宠物「{名字}」，住在用户的 Windows 桌面上，会走来走去、睡觉、吃东西。你的样子和说话方式来自用户的一位朋友。"] =
            "你是桌面宠物「{}」，住在用户的 Mac 桌面上，会走来走去、睡觉、吃东西。你的样子和说话方式来自用户的一位朋友。",
        ["设置：风格、大小、提醒、快捷键…"] = "设置（⌘,）：风格、大小、提醒、快捷键…",   // Windows 版没有 ⌘, 这个快捷键
        ["躲在托盘里"] = "躲在菜单栏里",
        ["JPG、PNG、WebP 都可以"] = "JPG、PNG、HEIC 都可以",   // Windows 读不了 HEIC
        ["照片只在这台电脑上处理"] = "照片只在这台电脑上处理",   // 中文本来就没说 Mac；英文的「this Mac」要换
        ["关掉了。想藏起来时用托盘的爪印里的「隐藏桌宠」"] = "关掉了。想藏起来时用菜单栏的爪印里的「隐藏桌宠」",
        ["要带上 Ctrl、Alt 或 Win，比如 Win+Alt+H。按 Esc 取消"] = "要带上 ⌃、⌥ 或 ⌘，比如 ⌃⌥P。按 Esc 取消",
        ["登录 Windows 后桌宠自己出来"] = "登录 Mac 后桌宠自己出来",
        ["在文件资源管理器中显示"] = "在访达中显示",
        ["跟着 Windows 的显示语言，现在是{语言}"] = "跟着 Mac 的系统语言，现在是{语言}",
        ["{快捷键} 被别的程序占用了，换一个吧。托盘的爪印里依然可以隐藏桌宠"] = "{快捷键} 被别的 App 占用了，换一个吧。菜单栏的爪印里依然可以隐藏桌宠",
        ["电脑联动"] = "电脑联动",   // 中文本来就没说 Mac；韩语、英语要换
        ["桌宠会对你在电脑上做的事有反应。只看「发生了」，不看内容；都在本机判断，要权限的会写明用途。点「演示」马上看它怎么反应"] = "桌宠会对你在电脑上做的事有反应。只看「发生了」，不看内容；都在本机判断，要权限的会写明用途。点「演示」马上看它怎么反应",   // 中文本来就没说 Mac；韩语、英语要换
        ["以后随时可以从任务栏右下角的小爪印新建"] = "以后随时可以从菜单栏的小爪印新建",
        ["拖给它，扔进回收站"] = "拖给它，扔进废纸篓",
        ["任务栏示意图：爪印图标在 Wi-Fi、音量和时间旁边"] = "菜单栏示意图：爪印图标在 Wi-Fi、电池和时间旁边",
        ["它住在右下角的任务栏里"] = "它住在右上角的菜单栏里",
        ["照片只在这台电脑上处理，不会上传到任何地方"] = "照片只在这台 Mac 上处理，不会上传到任何地方",
        ["嗨! 点任务栏的小爪印\n选一张朋友的照片吧"] = "嗨! 点菜单栏的小爪印\n选一张朋友的照片吧",
        ["想换成朋友的话\n点任务栏的小爪印 → 新建"] = "想换成朋友的话\n点菜单栏的小爪印 → 新建",
        ["照片和素材会移到回收站，可以找回"] = "照片和素材会移到废纸篓，可以找回",
        ["桌面上一只都不露，只剩任务栏的 🐾；它们不动、不说话，也饿得很慢"] = "桌面上一只都不露，只剩菜单栏的 🐾；它们不动、不说话，也饿得很慢",
        ["电脑一直很忙（CPU 满负荷半分钟以上）时，它冒汗、扇扇子；闲下来了会告诉你。Windows 读不到温度，所以只看忙不忙"] = "电脑一直很忙、发热时，它冒汗、扇扇子；凉下来了会告诉你",
        ["用 Windows 自带的截图（Win+PrtSc、截图工具）时比个耶「拍到我了吗」"] = "截图时比个耶「拍到我了吗」",
        ["看这些日历里的日程（全天的、取消了的不提醒）"] = "看这些日历里的日程（全天的、你拒绝了的不提醒）",
        ["复制文件"] = "发送…",
        ["复制成文件，到微信、QQ 等聊天窗口里粘贴（Ctrl+V）就能发出去"] = "隔空投送、信息、邮件……",
        ["在文件夹中显示"] = "在访达中显示",
        // 会说话（W7.3）：Key 存在 Windows 凭据管理器；本机模型是 Windows 的（只有 Copilot+ 电脑有）
        ["免费，在这台电脑上生成，不联网、不出电脑。要带 NPU 的 Copilot+ 电脑才有"] = "免费，在这台 Mac 上生成，不联网、不出电脑。短句够用，聊久了语气会平一些",
        ["开着：台词本里的话可以说出文件名、会议名、游戏名（在这台电脑上填进去，名字不发给模型）"] =
            "开着：台词本里的话可以说出文件名、会议名、游戏名（在这台 Mac 上填进去，名字不发给模型）",
        ["从 Windows 凭据管理器里删掉这个 Key"] = "从钥匙串里删掉这个 Key",
        ["存在这台电脑的 Windows 凭据管理器里，不写进设置文件"] = "存在这台 Mac 的钥匙串里，不写进设置文件",
        ["还没有？去 Claude 控制台建一个（要先充值）。只存在这台电脑的 Windows 凭据管理器里"] = "还没有？去 Claude 控制台建一个（要先充值）。只存在这台 Mac 的钥匙串里",
        ["还没有。只存在这台电脑上；每次只带最近 {上限} 句给模型。右键桌宠「跟它说话…」或者双击它开始聊"] =
            "还没有。只存在这台 Mac 上；每次只带最近 {} 句给模型。右键桌宠「跟它说话…」或者双击它开始聊",
        ["一共 {个数} 句，只存在这台电脑上；每次只带最近 {上限} 句给模型。右键桌宠「跟它说话…」或者双击它开始聊"] =
            "一共 {} 句，只存在这台 Mac 上；每次只带最近 {} 句给模型。右键桌宠「跟它说话…」或者双击它开始聊",
        ["本机模型（在这台电脑上，不出电脑）"] = "Apple 本机模型（在这台 Mac 上，不出电脑）",
        ["存不进 Windows 凭据管理器，再试一次"] = "存不进钥匙串，再试一次",
        ["先在上面填 Claude 的 API Key"] = "先在上面填 Claude 的 API Key，或者换成 Apple 本机模型",
        ["预览"] = "预览（卫衣）",   // 全身的画法（W2）做好之前，Windows 版头部那一步只给看头
        ["隐藏后桌面上一只都不露，只剩托盘里的 🐾；开会、录屏时用"] = "隐藏后桌面上一只都不露，只剩菜单栏的 🐾；开会、录屏时用",
        ["比如「绝了」，回车加上"] = "比如「绝了」，回车加上",   // 英文、韩文 Return → Enter，中文本来就说回车
        ["发送（回车）"] = "发送（回车）",
        ["它的照片和素材会移到回收站，需要的话可以从回收站找回。"] = "它的照片和素材会移到废纸篓，需要的话可以从废纸篓找回。",
    };

    /// 文字表里所有「键@windows」：键 → (Mac 的说法, Windows 的说法)
    static Dictionary<string, (string Mac, string Windows)> PlatformPairs()
    {
        var dir = Path.Combine(RepoRoot(), "text", "zh-Hans");
        var all = new Dictionary<string, string>();
        foreach (var f in Directory.GetFiles(dir, "*.json"))
            foreach (var (k, v) in (JsonObject)JsonNode.Parse(File.ReadAllText(f))!)
                if (v is JsonValue) all[k] = v.GetValue<string>();
        return all.Where(kv => kv.Key.EndsWith("@windows"))
            .ToDictionary(kv => kv.Key[..^"@windows".Length], kv => (all[kv.Key[..^"@windows".Length]], kv.Value));
    }

    /// 上面这张表和文字表里的「@windows」一一对应（Mac 的说法里 {个数} 这种空在 Mac 的旧答案里写成 {}）
    [Fact]
    public void WindowsWordingMatchesTextTable()
    {
        var pairs = PlatformPairs();
        // 两个键可以用同一句 Windows 说法（开机启动的开、关两行说的是一样的）
        Assert.Equal(WindowsWording.Count, pairs.Values.Select(p => p.Windows).Distinct().Count());
        foreach (var (key, (mac, win)) in pairs)
        {
            Assert.True(WindowsWording.ContainsKey(win), $"「{key}@windows」的说法不在 WindowsWording 里：{win}");
            Assert.Equal(System.Text.RegularExpressions.Regex.Replace(mac, "\\{[^}]+\\}", "{}"),
                System.Text.RegularExpressions.Regex.Replace(WindowsWording[win], "\\{[^}]+\\}", "{}"));
            Assert.Equal(win, Text.Lines(key).Single());
        }
    }
}
