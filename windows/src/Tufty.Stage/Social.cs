using Tufty.Core;

namespace Tufty.Stage;

/// 一只桌宠在舞台上的样子（给几只之间的规则用）。桌面坐标（y 朝上），X / Y 是脚底
public readonly record struct SocialPet(int Id, double X, double Y = 0, double Width = 90, nint? Surface = null, bool Grounded = true,
                                        PetMode Mode = PetMode.Idle, WalkGoal? Goal = null, double Lo = 0, double Hi = 1440)
{
    public WalkGoal WalkGoal => Goal ?? new WalkGoal.Wander(0);

    /// 和另一只站在同一个地面上（同一个窗口顶边，或者都在同一块屏幕的底上）
    public bool SameGround(SocialPet o) => Grounded && o.Grounded && Surface == o.Surface && Math.Abs(Y - o.Y) < 4;

    /// 能走的范围里有这个 x（站在窗口上 = 那条顶边，站在地上 = 屏幕）
    public bool InBounds(double x) => x >= Lo && x <= Hi;
}

/// 几只桌宠之间的规则：碰到打招呼、抢食物、挨着睡。只算「谁和谁、去哪」，不碰窗口，可以直接测试。
/// 照着 Mac 版 Sources/PetStage/Social.swift 翻的
public static class Social
{
    /// 同一对多久内不重复打招呼（秒）
    public const double PairCooldown = 90;
    /// 一只刚打过招呼，多久内不再和别的打（免得三只挤在一起挥个不停）
    public const double PetCooldown = 20;

    /// 一对（不分先后）
    public readonly record struct Pair
    {
        public readonly int A, B;
        public Pair(int x, int y) { A = Math.Min(x, y); B = Math.Max(x, y); }
    }

    /// 这一帧碰到的：同一个地面上、都有空、身子挨上了，而且这一对、这两只最近都没打过招呼。
    /// 每只最多一对。返回（先打招呼的，回应的）：走过去的那只先开口。px = 一个「点」几个像素（挨上的余量 6 点）
    public static List<(int First, int Second)> Meetings(IReadOnlyList<SocialPet> pets, double now,
                                                         IReadOnlyDictionary<Pair, double> lastPair,
                                                         IReadOnlyDictionary<int, double> lastPet, double px = 1)
    {
        bool Free(SocialPet p) =>
            PetBrain.CanMeet(p.Mode, p.WalkGoal) && now - lastPet.GetValueOrDefault(p.Id, double.NegativeInfinity) >= PetCooldown;
        var candidates = new List<(double D, int I, int J)>();
        for (int i = 0; i < pets.Count; i++)
        {
            if (!Free(pets[i])) continue;
            for (int j = i + 1; j < pets.Count; j++)
            {
                if (!Free(pets[j]) || !pets[i].SameGround(pets[j])) continue;
                double d = Math.Abs(pets[i].X - pets[j].X);
                if (d > (pets[i].Width + pets[j].Width) / 2 + 6 * px
                    || now - lastPair.GetValueOrDefault(new Pair(pets[i].Id, pets[j].Id), double.NegativeInfinity) < PairCooldown) continue;
                candidates.Add((d, i, j));
            }
        }
        var used = new HashSet<int>();
        var output = new List<(int, int)>();
        // 稳定排序（和 Swift 的 sorted 一样：距离一样时按原来的顺序）
        foreach (var (_, i, j) in candidates.OrderBy(c => c.D))
        {
            if (used.Contains(i) || used.Contains(j)) continue;
            used.Add(i); used.Add(j);
            bool iWalks = pets[i].Mode == PetMode.Walking, jWalks = pets[j].Mode == PetMode.Walking;
            output.Add(jWalks && !iWalks ? (pets[j].Id, pets[i].Id) : (pets[i].Id, pets[j].Id));
        }
        return output;
    }

    /// 每只去吃哪一份（foods 的下标；null = 不去 / 没有吃的）。
    /// 先按距离从近到远一只配一份，这样两只会各吃各的；吃的不够分时，没分到的去最近那份——和别的抢
    public static int?[] AssignFood(IReadOnlyList<(double X, bool Wants)> pets, IReadOnlyList<double> foods)
    {
        var output = new int?[pets.Count];
        if (foods.Count == 0) return output;
        var pairs = new List<(double D, int I, int F)>();
        for (int i = 0; i < pets.Count; i++)
        {
            if (!pets[i].Wants) continue;
            for (int f = 0; f < foods.Count; f++) pairs.Add((Math.Abs(pets[i].X - foods[f]), i, f));
        }
        var taken = new HashSet<int>();
        foreach (var (_, i, f) in pairs.OrderBy(p => p.D))
        {
            if (output[i] != null || taken.Contains(f)) continue;
            output[i] = f;
            taken.Add(f);
        }
        for (int i = 0; i < pets.Count; i++)
        {
            if (!pets[i].Wants || output[i] != null) continue;
            int best = 0;
            for (int f = 1; f < foods.Count; f++)
                if (Math.Abs(foods[f] - pets[i].X) < Math.Abs(foods[best] - pets[i].X)) best = f;
            output[i] = best;
        }
        return output;
    }

    /// 和谁抢：每只要去的那份，还有别的也要去 → 抢
    public static bool[] Racing(IReadOnlyList<int?> targets) =>
        targets.Select(t => t != null && targets.Count(x => x == t) > 1).ToArray();

    /// 你离开了，大家要去睡：同一个地面上（离得不太远）先让一只睡下（已经有在睡的就不用等，id 最小的那只先睡），
    /// 别的等它睡下再挨过去，不各睡各的
    public static bool WaitsForBuddy(SocialPet me, IReadOnlyList<SocialPet> pets, double maxDistance = 700)
    {
        if (!me.Grounded || me.Mode == PetMode.Sleeping) return false;
        var group = pets.Where(p => p.Id != me.Id && p.SameGround(me) && Math.Abs(p.X - me.X) <= maxDistance).ToList();
        if (group.Count == 0 || group.Any(p => p.Mode == PetMode.Sleeping)) return false;
        return group.Any(p => p.Id < me.Id);
    }

    /// 挨着睡的位置：同一个地面上离它最近、在睡觉的同伴旁边（靠它这一边；这边有人了就另一边，两边都有人就算了）。
    /// 离得太远（maxDistance 外）不去
    public static double? SleepSpot(SocialPet me, IReadOnlyList<SocialPet> pets, double maxDistance = 700)
    {
        if (!me.Grounded || me.Mode == PetMode.Sleeping) return null;
        SocialPet? nearest = null;
        foreach (var p in pets)
        {
            if (p.Id == me.Id || p.Mode != PetMode.Sleeping || !p.SameGround(me) || Math.Abs(p.X - me.X) > maxDistance) continue;
            if (nearest == null || Math.Abs(p.X - me.X) < Math.Abs(nearest.Value.X - me.X)) nearest = p;
        }
        if (nearest is not { } s) return null;
        double gap = (me.Width + s.Width) / 2 * 0.72;              // 挤一挤：身子稍微叠一点
        double near = me.X < s.X ? -1 : 1;
        foreach (double side in new[] { near, -near })
        {
            double spot = s.X + side * gap;
            if (!me.InBounds(spot)) continue;
            bool occupied = pets.Any(k =>
            {
                if (k.Id == me.Id || k.Id == s.Id || !k.SameGround(me)) return false;
                if (k.WalkGoal is WalkGoal.Snuggle sn && k.Mode == PetMode.Walking && Math.Abs(sn.X - spot) < gap * 0.6) return true;
                return Math.Abs(k.X - spot) < gap * 0.6;
            });
            if (!occupied) return spot;
        }
        return null;
    }
}
