namespace Tufty.Core;

/// 可以指定种子的随机数，测试时结果固定。和 Mac 版 PetRandom（SplitMix64）一样，
/// 取小数、取整数、随便挑一个的算法也照 Swift 标准库（swiftlang/swift stdlib 的
/// FloatingPointRandom.swift、Random.swift、Collection.swift）翻：同一个种子，两边挑出来的一样
public sealed class PetRandom
{
    ulong state;

    public PetRandom(ulong seed) { state = seed; }

    /// 测试用：永远给 0（取小数永远是 0、挑永远挑第一个），和 Mac 测试里的 Fixed 一样
    internal static PetRandom AlwaysZero() => new(0) { zero = true };
    bool zero;

    public PetRandom()
    {
        Span<byte> b = stackalloc byte[8];
        System.Security.Cryptography.RandomNumberGenerator.Fill(b);
        state = BitConverter.ToUInt64(b);
    }

    /// SplitMix64
    public ulong Next()
    {
        if (zero) return 0;
        unchecked
        {
            state += 0x9E3779B97F4A7C15;
            ulong z = state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
            return z ^ (z >> 31);
        }
    }

    /// 0 ..< upperBound（Swift 的 next(upperBound:)：Lemire 的方法）
    public ulong Next(ulong upperBound)
    {
        if (upperBound == 0) throw new ArgumentOutOfRangeException(nameof(upperBound));
        ulong random = Next();
        ulong high = Math.BigMul(random, upperBound, out ulong low);
        if (low < upperBound)
        {
            ulong t = unchecked(0 - upperBound) % upperBound;
            while (low < t)
            {
                random = Next();
                high = Math.BigMul(random, upperBound, out low);
            }
        }
        return high;
    }

    const ulong MaxSignificand = 1UL << 53;
    const double HalfUlp = 1.0 / MaxSignificand;   // Double.ulpOfOne / 2

    /// 0 ..< 1（Swift 的 Double.random(in: 0..<1)：取低 53 位）
    public double NextDouble() => (Next() & (MaxSignificand - 1)) * HalfUlp;

    /// lo ... hi，两头都可能取到（Swift 的 Double.random(in: lo...hi)）
    public double NextDouble(double lo, double hi)
    {
        ulong r = Next(MaxSignificand + 1);
        if (r == MaxSignificand) return hi;
        return (hi - lo) * (r * HalfUlp) + lo;
    }

    public double NextDouble((double Lo, double Hi) range) => NextDouble(range.Lo, range.Hi);

    /// 0 ..< count（Swift 的 Int.random(in: 0..<count)）
    public int NextInt(int count) => (int)Next((ulong)count);

    /// 随便挑一个（Swift 的 randomElement(using:)）；空的是 default
    public T? Pick<T>(IReadOnlyList<T> a) => a.Count == 0 ? default : a[NextInt(a.Count)];
}

/// 一个点（屏幕坐标）
public readonly record struct PointD(double X, double Y);

/// 一个框（屏幕坐标）
public readonly record struct RectD(double X, double Y, double Width, double Height)
{
    public double MinX => X;
    public double MinY => Y;
    public double MaxX => X + Width;
    public double MaxY => Y + Height;
    public double MidX => X + Width / 2;
    public double MidY => Y + Height / 2;
}
