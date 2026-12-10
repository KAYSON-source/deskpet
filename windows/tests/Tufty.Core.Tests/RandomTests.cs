namespace Tufty.Core.Tests;

/// 随机数和 Mac 版一模一样：同一个种子挑出来的一样（这样两边的测试题能共用）
public class RandomTests
{
    /// SplitMix64 公开的标准答案（种子 0）
    [Fact]
    public void SplitMix64KnownValues()
    {
        var r = new PetRandom(0);
        Assert.Equal(0xe220a8397b1dcdafUL, r.Next());
        Assert.Equal(0x6e789e6aa1b965f4UL, r.Next());
        Assert.Equal(0x06c45d188009454fUL, r.Next());
    }

    /// 取小数、取整数、随便挑，都按 Swift 标准库的算法从 Next() 算出来
    [Fact]
    public void DerivedLikeSwift()
    {
        var raw = new PetRandom(42);
        var r = new PetRandom(42);
        // Double.random(in: 0..<1) = 低 53 位 × 2⁻⁵³
        ulong n = raw.Next();
        Assert.Equal((n & ((1UL << 53) - 1)) * Math.Pow(2, -53), r.NextDouble());
        // Int.random(in: 0..<10) = Lemire：乘法的高 64 位（这个种子不用重抽）
        n = raw.Next();
        ulong hi = Math.BigMul(n, 10UL, out ulong lo);
        Assert.True(lo >= 10);
        Assert.Equal((int)hi, r.NextInt(10));
        // Double.random(in: 2...5) = 0 ..< 2⁵³+1 里抽一个 r，(5-2) × r × 2⁻⁵³ + 2
        n = raw.Next();
        ulong ub = (1UL << 53) + 1;
        hi = Math.BigMul(n, ub, out lo);
        Assert.True(lo >= ub);
        Assert.Equal(3 * (hi * Math.Pow(2, -53)) + 2, r.NextDouble(2, 5));
        // 每次都只用一个数：之后还对得上
        Assert.Equal(raw.Next(), r.Next());
    }

    /// Mac 版的固定数：几只桌宠错开出发的间隔
    [Fact]
    public void MacConstants()
    {
        Assert.Equal(0.9, Dispatcher.Stagger);
        Assert.Equal(PetBrain.AutoHideDelay, 25);
        Assert.Equal(4, Pomodoro.RoundsPerCycle);
    }
}
