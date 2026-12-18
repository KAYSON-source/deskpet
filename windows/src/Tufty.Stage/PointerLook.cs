namespace Tufty.Stage;

internal struct PointerLook
{
    public Vec Value { get; private set; }

    public Vec Sample(double dx, double dy, double dt, bool enabled)
    {
        if (!double.IsFinite(dt) || dt <= 0) return Value;
        Vec target = default;
        if (enabled && double.IsFinite(dx) && double.IsFinite(dy))
        {
            double weight = Math.Clamp((235 - double.Hypot(dx, dy)) / 65, 0, 1);
            target = new Vec(Math.Clamp(dx / 112, -1, 1) * weight, Math.Clamp(dy / 104, -.3, 1) * weight);
        }
        if (Value == target) return Value;
        Value += (target - Value) * (1 - Math.Exp(-10 * dt));
        if (double.Hypot(target.X - Value.X, target.Y - Value.Y) < .001) Value = target;
        return Value;
    }
}
