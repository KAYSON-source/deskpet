namespace Tufty.Core.Tests;

/// 大脑测试共用的小工具（和 Mac 版测试里的 run / tick / lines 一样）
static class B
{
    public const double Frame = 1.0 / 60;

    public static PetBrain Make(ulong seed = 1) => new(new PetRandom(seed));

    public static BrainInput In(double feetX = 700, bool food = false, bool mouseOver = false, bool mouseNear = false,
                                (double, double)? span = null, PointD? jump = null, double? sleepSpot = null,
                                bool racing = false, bool waitForBuddy = false, RectD? area = null) =>
        new(Frame)
        {
            FeetX = feetX, FoodAvailable = food, MouseOverPet = mouseOver, MouseNearPet = mouseNear, Span = span,
            JumpTarget = jump, SleepSpot = sleepSpot, Racing = racing, WaitForBuddy = waitForBuddy,
            Area = area ?? new RectD(0, 0, 1440, 875),
        };

    /// 用「瞬移的假身体」跑大脑：随便走走立刻到达、掉下来立刻落稳。走去躲边不会自动到达。返回这段时间里的全部效果
    public static List<PetEffect> Run(PetBrain b, double seconds, BrainInput? input = null, Func<PetBrain, bool>? until = null)
    {
        var output = new List<PetEffect>();
        input ??= new BrainInput(Frame);
        double end = b.T + seconds;
        while (b.T < end)
        {
            b.Tick(input);
            if (b.Mode == PetMode.Falling) b.Handle(new BodyEvent.Landed(0, true));
            if (b.Mode is PetMode.Walking or PetMode.Rolling && b.Goal is WalkGoal.Wander) b.Handle(new BodyEvent.Arrived());
            output.AddRange(b.Drain());
            if (until != null && until(b)) break;
        }
        return output;
    }

    /// 只跑大脑（身体不动）
    public static List<PetEffect> Tick(PetBrain b, double seconds, BrainInput? input = null)
    {
        var output = new List<PetEffect>();
        input ??= new BrainInput(Frame);
        double end = b.T + seconds;
        while (b.T < end) { b.Tick(input); output.AddRange(b.Drain()); }
        return output;
    }

    public static List<string> Lines(IEnumerable<PetEffect> effects) =>
        effects.OfType<PetEffect.Say>().Select(s => s.Text).ToList();

    /// 落地站稳、闲着的大脑
    public static PetBrain Standing(ulong seed = 1, PetPersonality p = PetPersonality.Easygoing)
    {
        var b = Make(seed);
        b.Personality = p;
        b.AutoHide = false;
        b.Start();
        b.Handle(new BodyEvent.Landed(0, true));
        b.Drain();
        return b;
    }

    public static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;
    public static readonly DateTimeOffset T0 = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
    public static DateTimeOffset At(double s) => T0.AddSeconds(s);
}
