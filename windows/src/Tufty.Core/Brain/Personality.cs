namespace Tufty.Core;

/// 性格：同一套动作，不同的脾气。影响走动、发呆多久、话多不多、多久去躲边、亲密度涨多快、说什么话。
/// 照着 Mac 版 Sources/PetCore/Personality.swift 翻，数字和台词一样
public static class PetPersonalityInfo
{
    public static string Title(this PetPersonality p) => p switch
    {
        PetPersonality.Easygoing => "随和", PetPersonality.Lively => "活泼", PetPersonality.Lazy => "慵懒",
        PetPersonality.Clingy => "黏人", _ => "傲娇",
    };

    /// 一句话说明（选性格时显示）
    public static string Blurb(this PetPersonality p) => p switch
    {
        PetPersonality.Easygoing => "不吵不闹，自己溜达，偶尔找你说句话",
        PetPersonality.Lively => "停不下来，到处跑，话也多",
        PetPersonality.Lazy => "能躺着绝不站着，没事就打个盹",
        PetPersonality.Clingy => "总想待在你身边，摸一摸就特别开心",
        _ => "嘴上说不要，其实很在意你",
    };

    /// 选性格时的示范台词
    public static string Sample(this PetPersonality p) => p switch
    {
        PetPersonality.Easygoing => "今天也要加油鸭",
        PetPersonality.Lively => "出去玩嘛出去玩嘛!",
        PetPersonality.Lazy => "哈~欠…让我再躺会儿",
        PetPersonality.Clingy => "你去哪我就去哪~",
        _ => "哼，才不是在等你呢",
    };

    // MARK: 行为参数

    /// 闲下来时去溜达的概率（其余是原地发呆）
    public static double WanderChance(this PetPersonality p) => p switch
    {
        PetPersonality.Lively => 0.75, PetPersonality.Lazy => 0.3, _ => 0.55,
    };

    /// 每次发呆多久（秒）
    public static (double Lo, double Hi) IdleRange(this PetPersonality p) => p switch
    {
        PetPersonality.Lively => (1, 3), PetPersonality.Lazy => (4, 8), _ => (2, 5),
    };

    /// 发呆时自己冒一句话的概率
    public static double ChatChance(this PetPersonality p) => p switch
    {
        PetPersonality.Lively or PetPersonality.Clingy => 0.2, PetPersonality.Lazy => 0.08, _ => 0.1,
    };

    /// 走路速度倍数
    public static double WalkScale(this PetPersonality p) => p switch
    {
        PetPersonality.Lively => 1.25, PetPersonality.Lazy => 0.75, _ => 1,
    };

    /// 多久不理它就去躲边：倍数（黏人的不舍得走）
    public static double AutoHideScale(this PetPersonality p) => p switch
    {
        PetPersonality.Lively => 1.6, PetPersonality.Lazy => 0.8, PetPersonality.Clingy => 3, _ => 1,
    };

    /// 亲密度涨多快
    public static double AffectionScale(this PetPersonality p) => p switch
    {
        PetPersonality.Clingy => 1.5, PetPersonality.Tsundere => 0.8, _ => 1,
    };

    /// 发呆时自己打个盹的概率（只有慵懒的会）
    public static double NapChance(this PetPersonality p) => p == PetPersonality.Lazy ? 0.15 : 0;

    /// 不走动时：坐下 / 趴着 / 伸懒腰的概率（其余是站着发呆）
    public static double SitChance(this PetPersonality p) => p switch
    {
        PetPersonality.Lazy => 0.25, PetPersonality.Lively => 0.1, _ => 0.2,
    };

    public static double LieChance(this PetPersonality p) => p switch
    {
        PetPersonality.Lazy => 0.35, PetPersonality.Lively => 0.05, _ => 0.12,
    };

    public static double StretchChance(this PetPersonality p) => p == PetPersonality.Lazy ? 0.12 : 0.08;

    /// 坐着 / 趴着多久（秒）
    public static (double Lo, double Hi) RestRange(this PetPersonality p) => p switch
    {
        PetPersonality.Lazy => (8, 18), PetPersonality.Lively => (3, 6), _ => (5, 11),
    };

    /// 走动时改成打滚的概率
    public static double RollChance(this PetPersonality p) => p switch
    {
        PetPersonality.Lively => 0.18, PetPersonality.Lazy => 0.03, _ => 0.07,
    };

    /// 走动时旁边有窗口，跳上去的概率
    public static double ClimbChance(this PetPersonality p) => p switch
    {
        PetPersonality.Lively => 0.35, PetPersonality.Lazy => 0.05, _ => 0.18,
    };

    // MARK: 台词

    public static string[] IdleLines(this PetPersonality p) => p switch
    {
        PetPersonality.Lively => ["出去玩嘛出去玩嘛!", "我精力超多的!", "嘿嘿嘿~", "来比赛跑步吧!", "无聊无聊无聊~"],
        PetPersonality.Lazy => ["好困…", "躺平中…", "哈~欠", "不想动…", "(发呆)"],
        PetPersonality.Clingy => ["你在干嘛呀~ 看看我嘛", "不许不理我!", "我一直在这儿陪你哦", "想你了", "摸摸我的头嘛"],
        PetPersonality.Tsundere => ["哼，才没有在等你", "你忙你的，不用管我", "……(偷看你)", "无聊死了，才不是想你陪"],
        _ => PetBrain.IdleLinesDefault,
    };

    public static string[] PetLines(this PetPersonality p) => p switch
    {
        PetPersonality.Lively => ["耶耶耶!", "再来再来!", "嘻嘻好痒~", "开心到转圈!"],
        PetPersonality.Lazy => ["嗯…舒服…", "继续…zzz", "就这样别停…"],
        PetPersonality.Clingy => ["最喜欢你了!", "不要停~", "(紧紧抱住)", "再多摸一会儿嘛"],
        PetPersonality.Tsundere => ["哼…才不是因为喜欢你", "也、也就一般舒服吧", "勉强让你摸一下", "……再摸一下也行"],
        _ => PetBrain.PetLinesDefault,
    };

    public static string[] PokeLines(this PetPersonality p) => p switch
    {
        PetPersonality.Lively => ["哇哦!", "再戳一下!", "嘿! 抓不到我~"],
        PetPersonality.Lazy => ["嗯…?", "别吵…", "让我躺会儿"],
        PetPersonality.Clingy => ["你终于理我啦!", "嘿嘿~", "陪我玩吗?"],
        PetPersonality.Tsundere => ["干嘛啦!", "笨蛋", "别碰我…(其实还好)", "哼!"],
        _ => PetBrain.PokeLinesDefault,
    };

    public static string[] EatLines(this PetPersonality p) => p switch
    {
        PetPersonality.Lively => ["好吃好吃!", "还要还要!", "嗷呜~"],
        PetPersonality.Lazy => ["嗯…好吃…", "吃饱了就睡", "嚼…嚼…"],
        PetPersonality.Clingy => ["你给的最好吃!", "谢谢你~", "幸福~"],
        PetPersonality.Tsundere => ["也就还行吧", "下次多带点", "才、才不是特别好吃"],
        _ => PetBrain.EatLinesDefault,
    };

    // MARK: 和同伴

    /// 闲着时旁边有同伴在睡觉，去挨着它睡的概率
    public static double SnuggleChance(this PetPersonality p) => p switch
    {
        PetPersonality.Lazy => 0.6, PetPersonality.Clingy => 0.5, PetPersonality.Easygoing => 0.3,
        PetPersonality.Tsundere => 0.25, _ => 0.12,
    };

    /// 碰到同伴先打招呼
    public static string[] GreetLines(this PetPersonality p, string name) => p switch
    {
        PetPersonality.Lively => [$"{name}! 来玩呀!", $"哟吼~ {name}!", "比赛跑步吗?"],
        PetPersonality.Lazy => ["嗯…嗨", "(挥挥手)", $"{name}…你也困吗"],
        PetPersonality.Clingy => [$"{name}~ 好想你!", "抱抱!", "一起玩嘛~"],
        PetPersonality.Tsundere => ["哼，是你啊", "才、才不是特意来找你的", $"{name}…你挡路了"],
        _ => [$"嗨，{name}!", "你好呀~", "又见面啦"],
    };

    /// 回应同伴的招呼
    public static string[] ReplyLines(this PetPersonality p) => p switch
    {
        PetPersonality.Lively => ["来啦来啦!", "耶! 一起玩!", "嗨嗨嗨!"],
        PetPersonality.Lazy => ["嗯…", "(眯眼挥手)", "早…"],
        PetPersonality.Clingy => ["最喜欢你啦~", "嘿嘿 你来啦", "(蹭蹭)"],
        PetPersonality.Tsundere => ["哼", "……嗨", "谁要理你啊(挥手)"],
        _ => ["嗨嗨~", "你也好呀", "嘿!"],
    };

    /// 发现有同伴和它抢同一份吃的
    public static string[] RaceLines(this PetPersonality p) => p switch
    {
        PetPersonality.Lively => ["冲啊!", "我的我的!", "比谁快!"],
        PetPersonality.Lazy => ["诶…等等我", "让我先嘛…"],
        PetPersonality.Tsundere => ["那是我的!", "不许抢!"],
        _ => ["冲呀!", "我先看到的!", "那是我的!"],
    };

    /// 被同伴抢先吃掉了
    public static string[] LostFoodLines(this PetPersonality p, string name) => p switch
    {
        PetPersonality.Lively => ["啊! 被抢了!", $"{name}你好快!", "下次我一定赢!"],
        PetPersonality.Lazy => ["算了…你吃吧", "唉…慢了一步"],
        PetPersonality.Clingy => ["呜…我也想吃", $"{name}分我一口嘛"],
        PetPersonality.Tsundere => ["哼! 谁稀罕!", "我本来就不饿!", $"{name}你给我记住"],
        _ => ["啊，被抢先了", $"{name}手真快~", "那下次我先~"],
    };

    /// 抢赢了
    public static string[] WinLines(this PetPersonality p, string name) => p switch
    {
        PetPersonality.Tsundere => ["哼，手慢了吧", "早就说是我的"],
        PetPersonality.Lazy => ["嘿嘿…难得赢一次", "我也会跑的…"],
        PetPersonality.Clingy => ["对不起嘛~ 下次给你", "嘿嘿 我先到啦"],
        _ => ["嘿嘿 我先到的!", $"{name}你太慢啦~", "赢啦!"],
    };

    /// 走到睡着的同伴旁边，挨着睡下
    public static string[] SnuggleLines(this PetPersonality p) => p switch
    {
        PetPersonality.Clingy => ["挤一挤~", "贴贴…zzZ", "一起睡~"],
        PetPersonality.Tsundere => ["只是刚好困了而已…", "哼…借你旁边睡一下"],
        _ => ["我也困了…", "一起睡~", "挤一挤…zzZ"],
    };
}
