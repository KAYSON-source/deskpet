namespace Tufty.Core;

/// 性格：同一套动作，不同的脾气。影响走动、发呆多久、话多不多、多久去躲边、亲密度涨多快、说什么话。
/// 照着 Mac 版 Sources/PetCore/Personality.swift 翻，数字一样；文字在文字表 text/zh-Hans（personality.性格.…）
public static class PetPersonalityInfo
{
    static string K(PetPersonality p, string what) => $"personality.{Text.KeyOf(p)}.{what}";
    static (string, string) Name(string name) => ("名字", name);

    public static string Title(this PetPersonality p) => Text.One(K(p, "title"));

    /// 一句话说明（选性格时显示）
    public static string Blurb(this PetPersonality p) => Text.One(K(p, "blurb"));

    /// 选性格时的示范台词
    public static string Sample(this PetPersonality p) => Text.One(K(p, "sample"));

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

    public static string[] IdleLines(this PetPersonality p) => Text.Lines(K(p, "idle"));
    public static string[] PetLines(this PetPersonality p) => Text.Lines(K(p, "pet"));
    public static string[] PokeLines(this PetPersonality p) => Text.Lines(K(p, "poke"));
    public static string[] EatLines(this PetPersonality p) => Text.Lines(K(p, "eat"));
    // MARK: 和同伴

    /// 闲着时旁边有同伴在睡觉，去挨着它睡的概率
    public static double SnuggleChance(this PetPersonality p) => p switch
    {
        PetPersonality.Lazy => 0.6, PetPersonality.Clingy => 0.5, PetPersonality.Easygoing => 0.3,
        PetPersonality.Tsundere => 0.25, _ => 0.12,
    };

    /// 碰到同伴先打招呼
    public static string[] GreetLines(this PetPersonality p, string name) => Text.Lines(K(p, "greet"), Name(name));

    /// 回应同伴的招呼
    public static string[] ReplyLines(this PetPersonality p) => Text.Lines(K(p, "reply"));

    /// 发现有同伴和它抢同一份吃的
    public static string[] RaceLines(this PetPersonality p) => Text.Lines(K(p, "race"));

    /// 被同伴抢先吃掉了
    public static string[] LostFoodLines(this PetPersonality p, string name) => Text.Lines(K(p, "lostFood"), Name(name));

    /// 抢赢了
    public static string[] WinLines(this PetPersonality p, string name) => Text.Lines(K(p, "win"), Name(name));

    /// 走到睡着的同伴旁边，挨着睡下
    public static string[] SnuggleLines(this PetPersonality p) => Text.Lines(K(p, "snuggle"));

    /// 没有模型时随口回的话（聊天）
    public static string[] ChatLines(this PetPersonality p) => Text.Lines(K(p, "chat"));
}