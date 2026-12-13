using SkiaSharp;
using Tufty.Core;

namespace Tufty.Studio;

/// 在蒙版上画一笔（和 Mac 版 MaskPainter 一样）：软边圆笔刷，沿路径每隔一小段盖一个章。
///
/// 一笔里的覆盖度取「所有章里最大的那个」，最后才作用到蒙版上一次：
/// 所以同一笔来回涂也不会越涂越硬，涂得快慢（章密不密）结果都一样
public sealed class MaskPainter
{
    readonly int w, h;
    readonly bool erase;
    /// 笔刷半径（像素）
    readonly double r;
    /// 这一笔开始前的蒙版
    readonly byte[] before;
    /// 这一笔的覆盖度（0…255）
    readonly byte[] cov;
    (double x, double y)? last;

    /// radius：相对照片长边（0.02 = 长边的 2%）
    public MaskPainter(bool erase, double radius, int w, int h, byte[] mask)
    {
        this.w = w; this.h = h; this.erase = erase;
        r = Math.Max(1, radius * Math.Max(w, h));
        before = (byte[])mask.Clone();
        cov = new byte[w * h];
    }

    /// 笔刷画到这个点（归一化坐标）。返回这次改动的像素范围，蒙版已经就地更新
    public SKRectI? Add(double nx, double ny, byte[] mask)
    {
        double px = nx * w, py = ny * h;
        var dabs = new List<(double, double)>();
        if (last is { } a)
        {
            double d = Math.Sqrt((px - a.x) * (px - a.x) + (py - a.y) * (py - a.y));
            double step = Math.Max(1, r * 0.25);
            int k = (int)Math.Ceiling(d / step);
            for (int i = 1; i <= k; i++) { double t = (double)i / k; dabs.Add((a.x + (px - a.x) * t, a.y + (py - a.y) * t)); }
        }
        else dabs.Add((px, py));
        last = (px, py);
        SKRectI? dirty = null;
        foreach (var c in dabs)
            if (Stamp(c) is { } rect) dirty = dirty is { } dd ? SKRectI.Union(dd, rect) : rect;
        if (dirty is { } dr) Apply(dr, mask);
        return dirty;
    }

    /// 盖一个章：更新覆盖度，返回影响到的像素范围
    SKRectI? Stamp((double x, double y) c)
    {
        int x0 = Math.Max(0, (int)Math.Floor(c.x - r)), x1 = Math.Min(w - 1, (int)Math.Ceiling(c.x + r));
        int y0 = Math.Max(0, (int)Math.Floor(c.y - r)), y1 = Math.Min(h - 1, (int)Math.Ceiling(c.y + r));
        if (x0 > x1 || y0 > y1) return null;
        double r2 = r * r;
        for (int y = y0; y <= y1; y++)
        {
            double dy = y + 0.5 - c.y;
            for (int x = x0; x <= x1; x++)
            {
                double dx = x + 0.5 - c.x;
                double d2 = dx * dx + dy * dy;
                if (d2 >= r2) continue;
                byte v = Weight(Math.Sqrt(d2) / r);
                int i = y * w + x;
                if (v > cov[i]) cov[i] = v;
            }
        }
        return new SKRectI(x0, y0, x1 + 1, y1 + 1);
    }

    /// 笔刷软边：中间一半实心，外面一半平滑过渡到 0
    internal static byte Weight(double d)
    {
        if (d <= 0.5) return 255;
        if (d >= 1) return 0;
        double t = (1 - d) / 0.5;
        return (byte)Math.Round(t * t * (3 - 2 * t) * 255, MidpointRounding.AwayFromZero);
    }

    void Apply(SKRectI rect, byte[] mask)
    {
        for (int y = rect.Top; y < rect.Bottom; y++)
            for (int x = rect.Left; x < rect.Right; x++)
            {
                int i = y * w + x;
                uint c = cov[i];
                if (c == 0) continue;
                uint b = before[i];
                mask[i] = erase ? (byte)((b * (255 - c) + 127) / 255) : (byte)(b + ((255 - b) * c + 127) / 255);
            }
    }

    /// 把存下来的修改从头重放一遍
    public static byte[] Replay(IEnumerable<CutoutStroke> strokes, byte[] auto, int w, int h)
    {
        var mask = (byte[])auto.Clone();
        foreach (var s in strokes)
        {
            var p = new MaskPainter(s.Erase, s.Radius, w, h, mask);
            foreach (var (x, y) in s.Points) p.Add(x, y, mask);
        }
        return mask;
    }
}
