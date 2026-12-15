using Tufty.Core;

namespace Tufty.Stage;

/// 照片头现在该是什么表情（Mac Expression）：眼睛（睁 / 半闭 / 闭）× 嘴（闭 / 微张 / 张大）。
/// 只看 RigState，不存状态：同一时刻同一状态永远是同一个表情（截图、测试都稳定）
public static class Expression
{
    /// 表情图的下标（FaceFrames.Images）：眼睛 × 3 + 嘴
    public static int Index(in RigState s)
    {
        var (e, m) = Pick(s);
        return (int)e * 3 + (int)m;
    }

    public static (FaceEyes, FaceMouth) Pick(in RigState s)
    {
        var eyes = Blink(s.T + s.BlinkSeed);
        var mouth = FaceMouth.Closed;
        switch (s.Mode)
        {
            case PetMode.Sleeping:
                return (FaceEyes.Closed, FaceMouth.Closed);
            case PetMode.Eating:
                // 和 Q版小人低头嚼的节奏对上：抬头时张嘴，低头时咬下去
                mouth = Math.Abs(Math.Sin(s.ModeTime * 13)) < 0.5 ? FaceMouth.Small : FaceMouth.Closed;
                break;
            case PetMode.Happy:
                mouth = FaceMouth.Big;
                break;
            case PetMode.Excited:
                mouth = FaceMouth.Small;
                break;
            case PetMode.Dragging or PetMode.Falling:
                // 被拎起来先「啊！」一声，之后半张着嘴
                mouth = s.Mode == PetMode.Dragging && s.ModeTime > 0.9 ? FaceMouth.Small : FaceMouth.Big;
                eyes = FaceEyes.Open;
                break;
            case PetMode.Stretching:
            {
                // 伸懒腰顺便打个哈欠：伸到最开时闭眼张大嘴
                double k = s.StretchAmount;
                if (k > 0.6) return (FaceEyes.Closed, FaceMouth.Big);
                if (k > 0.25) return (FaceEyes.Half, FaceMouth.Small);
                break;
            }
            case PetMode.Rolling:
                return (FaceEyes.Closed, FaceMouth.Small);
        }
        if (s.Talking && mouth == FaceMouth.Closed) mouth = Talk(s.T);
        return (eyes, mouth);
    }

    /// 眨眼：大约每 3.6 秒一次，每次时间随机错开，偶尔连眨两下。一次 0.2 秒：半闭 → 闭 → 半闭
    public static FaceEyes Blink(double t)
    {
        const double period = 3.6;
        double i = Math.Floor(t / period);
        double start = i * period + Hash(i) * (period - 0.8);
        double d = t - start;
        if (Hash(i + 0.5) < 0.22 && d > 0.36) d -= 0.36;
        if (d < 0 || d > 0.2) return FaceEyes.Open;
        return d < 0.05 || d > 0.15 ? FaceEyes.Half : FaceEyes.Closed;
    }

    /// 说话：嘴一张一合，两个频率叠起来不那么机械
    public static FaceMouth Talk(double t) => Math.Sin(t * 19) + 0.6 * Math.Sin(t * 31 + 1) > 0.35 ? FaceMouth.Small : FaceMouth.Closed;

    /// 0…1 的伪随机数（同一个输入永远一样）
    static double Hash(double x)
    {
        double v = Math.Sin(x * 12.9898 + 4.1414) * 43758.5453;
        return v - Math.Floor(v);
    }
}
