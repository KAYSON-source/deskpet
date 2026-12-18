using Tufty.Core;

namespace Tufty.Stage;

public partial struct RigState
{
    internal readonly double BreathTime
    {
        get
        {
            double clock = T + BlinkSeed;
            return clock + .18 * Math.Sin(clock * .73);
        }
    }

    internal readonly (double Turn, double Lift) QuietGesture
    {
        get
        {
            if (Mode != PetMode.Idle || Hungry || AwaitingFood || Talking || Holding != null) return default;
            double phase = (Math.Max(T, ModeTime) + BlinkSeed) % 25;
            double strength = Math.Max(0, 1 - 2 * Look.Length) * Ease(.55);
            if (strength <= 0) return default;
            double Pulse(double center, double radius)
            {
                double d = Math.Abs(phase - center) / radius;
                return d < 1 ? strength * (.5 + .5 * Math.Cos(Math.PI * d)) : 0;
            }
            return (Pulse(2.4, .86) - Pulse(17.5, 1.08), Pulse(9.2, 1.15) - .32 * Pulse(10.45, .52));
        }
    }
}

/// 每个造型只保留开始姿势与已画出的姿势。物理接管后不从旧的中间帧恢复。
internal struct PoseBlend<T> where T : struct
{
    PetMode? mode;
    T? start, current;

    public T Sample(in RigState s, T target, Func<T, T, double, T> mix)
    {
        if (s.Mode is not (PetMode.Idle or PetMode.Walking or PetMode.Sitting or PetMode.Sleeping
            or PetMode.Lying or PetMode.Stretching) || s.Holding != null)
        {
            this = default;
            return target;
        }
        if (mode != s.Mode)
        {
            start = current;
            mode = s.Mode;
        }
        double k = s.Ease(s.Mode == PetMode.Walking ? .16 : s.Mode == PetMode.Sleeping ? .32 : .24);
        if (start is { } from && k < 1) target = mix(from, target, k);
        else start = null;
        current = target;
        return target;
    }
}
