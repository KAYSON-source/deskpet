namespace Tufty.Core;

/// 每只宠物只记自主选择。用户指令、提醒和到达后的停顿不计入。
internal sealed class FreeChoices
{
    PetMode? last;
    int repeats;
    double time = double.NegativeInfinity;
    double lastRoll = double.NegativeInfinity, lastStretch = double.NegativeInfinity;

    public bool CanStretch(double now) => now - lastStretch >= 24;

    public PetMode Accept(PetMode proposed, double now)
    {
        var previous = now - time < 18 ? last : null;
        var action = proposed switch
        {
            PetMode.Rolling when now - lastRoll < 24 => PetMode.Walking,
            PetMode.Stretching when !CanStretch(now) => PetMode.Idle,
            _ => proposed
        };
        if (previous == action)
            action = action switch
            {
                PetMode.Walking when repeats >= 2 => PetMode.Idle,
                PetMode.Idle when repeats >= 2 => PetMode.Sitting,
                PetMode.Sitting or PetMode.Lying => PetMode.Idle,
                _ => action
            };

        repeats = previous == action ? repeats + 1 : 1;
        last = action;
        time = now;
        if (action == PetMode.Rolling) lastRoll = now;
        if (action == PetMode.Stretching) lastStretch = now;
        return action;
    }
}
